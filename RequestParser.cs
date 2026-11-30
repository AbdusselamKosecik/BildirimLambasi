using System.Text;
using System.Text.Json;
using System.Web;

namespace BildirimLambasi;

/// <summary>Gelen isteğin çözümlenmiş hâli. Sound: null = varsayılan, false = bu bildirim sessiz.</summary>
internal sealed record ParsedRequest(bool IsHttp, string Method, string Path, string? Title, bool? Sound = null);

/// <summary>Gelen ham baytları çözümler: HTTP isteği mi, düz TCP metni mi; başlık ne.</summary>
internal static class RequestParser
{
    public const int MaxTitleLength = 300;

    private static readonly string[] HttpMethods = ["GET ", "POST ", "PUT ", "OPTIONS "];
    private static readonly string[] TitleKeys = ["title", "baslik", "başlık", "message", "text"];
    private static readonly string[] SoundKeys = ["sound", "ses"];

    public static bool LooksLikeHttp(ReadOnlySpan<byte> data)
    {
        var head = Encoding.ASCII.GetString(data[..Math.Min(8, data.Length)]);
        return HttpMethods.Any(m => head.StartsWith(m, StringComparison.Ordinal));
    }

    /// <summary>
    /// HTTP isteğinin toplam bayt uzunluğu (başlıklar + gövde). Henüz bilinemiyorsa
    /// veya istek HTTP değilse null — bu durumda okuyucu bağlantı kapanana kadar okur.
    /// </summary>
    public static int? TryGetExpectedLength(ReadOnlySpan<byte> data)
    {
        if (!LooksLikeHttp(data)) return null;
        int idx = data.IndexOf("\r\n\r\n"u8);
        if (idx < 0) return null;
        var headerLines = Encoding.ASCII.GetString(data[..idx]).Split("\r\n");
        int.TryParse(Header(headerLines, "Content-Length"), out var contentLength);
        return idx + 4 + Math.Max(0, contentLength);
    }

    public static ParsedRequest Parse(byte[] data)
    {
        if (!LooksLikeHttp(data))
            return FromPlainOrJson(false, "", "", Encoding.UTF8.GetString(data), "");

        int idx = data.AsSpan().IndexOf("\r\n\r\n"u8);
        var headerText = Encoding.UTF8.GetString(data, 0, idx < 0 ? data.Length : idx);
        var body = idx < 0 ? "" : Encoding.UTF8.GetString(data, idx + 4, data.Length - idx - 4);

        var lines = headerText.Split("\r\n");
        var requestLine = lines[0].Split(' ');
        var method = requestLine[0];
        var target = requestLine.Length > 1 ? requestLine[1] : "/";
        var path = target.Split('?')[0];

        if (method == "OPTIONS")
            return new ParsedRequest(true, method, path, null);

        // 1) Sorgu dizesi: /?title=Merhaba&sound=0
        int q = target.IndexOf('?');
        if (q >= 0)
        {
            var query = HttpUtility.ParseQueryString(target[(q + 1)..]);
            if (First(TitleKeys, k => Clean(query[k])) is { } t)
                return new ParsedRequest(true, method, path, t, First(SoundKeys, k => ParseBool(query[k])));
        }

        return FromPlainOrJson(true, method, path, body, Header(lines, "Content-Type") ?? "");
    }

    /// <summary>Gövdeyi sırayla JSON, form ve düz metin olarak dener.</summary>
    private static ParsedRequest FromPlainOrJson(bool isHttp, string method, string path, string body, string contentType)
    {
        body = body.Trim();
        if (body.Length == 0) return new ParsedRequest(isHttp, method, path, null);

        // 2) JSON: {"title":"Merhaba","sound":false}
        if (body.StartsWith('{'))
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                var title = First(TitleKeys, k =>
                    root.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? Clean(v.GetString()) : null);
                var sound = First(SoundKeys, k =>
                    root.TryGetProperty(k, out var v) ? v.ValueKind switch
                    {
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        JsonValueKind.String => ParseBool(v.GetString()),
                        JsonValueKind.Number => v.TryGetInt32(out var n) ? n != 0 : null,
                        _ => null,
                    } : (bool?)null);
                return new ParsedRequest(isHttp, method, path, title, sound);
            }
            catch (JsonException) { /* JSON değilse düz metin gibi davran */ }
        }

        // 3) Form: title=Merhaba&sound=0
        if (contentType.Contains("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))
        {
            var form = HttpUtility.ParseQueryString(body);
            if (First(TitleKeys, k => Clean(form[k])) is { } formTitle)
                return new ParsedRequest(isHttp, method, path, formTitle, First(SoundKeys, k => ParseBool(form[k])));
            // Anahtar yoksa (ör. PowerShell -Body "metin" varsayılan olarak form der) düz metne düş.
            body = HttpUtility.UrlDecode(body);
        }

        // 4) Düz metin
        return new ParsedRequest(isHttp, method, path, Clean(body));
    }

    private static T? First<T>(string[] keys, Func<string, T?> pick) where T : class
    {
        foreach (var k in keys) if (pick(k) is { } v) return v;
        return null;
    }

    private static bool? First(string[] keys, Func<string, bool?> pick)
    {
        foreach (var k in keys) if (pick(k) is { } v) return v;
        return null;
    }

    private static bool? ParseBool(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "1" or "true" or "on" or "yes" or "evet" => true,
        "0" or "false" or "off" or "no" or "hayir" or "hayır" => false,
        _ => null,
    };

    private static string? Header(string[] lines, string name)
    {
        foreach (var line in lines.Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon > 0 && line[..colon].Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
                return line[(colon + 1)..].Trim();
        }
        return null;
    }

    /// <summary>Tek satıra indirir, kırpar, uzunluğu sınırlar. Boşsa null.</summary>
    public static string? Clean(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var oneLine = string.Join(' ', s.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (oneLine.Length == 0) return null;
        return oneLine.Length > MaxTitleLength ? oneLine[..MaxTitleLength] + "…" : oneLine;
    }
}
