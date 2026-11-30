using System.Net;
using System.Net.Sockets;
using System.Text;

namespace BildirimLambasi;

/// <summary>
/// Portu dinleyen küçük sunucu. HttpListener yerine TcpListener kullanır: böylece
/// yönetici yetkisi / "netsh http add urlacl" gerekmeden tüm arayüzlerde dinleyebilir,
/// ayrıca HTTP olmayan düz TCP metnini de (ör. ncat) bildirim olarak kabul eder.
/// </summary>
internal sealed class NotificationServer : IDisposable
{
    private const int MaxRequestBytes = 64 * 1024;
    private static readonly TimeSpan ClientTimeout = TimeSpan.FromSeconds(5);

    private const string Usage =
        "Baslik gonderilmedi.\n" +
        "Ornekler:\n" +
        "  curl \"http://localhost:9998/?title=Merhaba\"\n" +
        "  curl -d \"Merhaba\" http://localhost:9998/\n" +
        "  curl -H \"Content-Type: application/json\" -d \"{\\\"title\\\":\\\"Merhaba\\\"}\" http://localhost:9998/\n";

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();

    /// <summary>(başlık, ses) — ses null ise varsayılan, false ise bu bildirim sessiz.</summary>
    public event Action<string, bool?>? NotificationReceived;

    public int Port { get; }

    public NotificationServer(int port)
    {
        Port = port;
        // Dual-stack: hem IPv4 hem IPv6. Yalnız IPv4 dinlenirse "localhost" önce ::1'e gider,
        // reddedilince ~2 sn sonra IPv4'e düşer — kısa zaman aşımlı istemciler (hook'lar) kaçırır.
        _listener = TcpListener.Create(port);
    }

    /// <exception cref="SocketException">Port kullanımdaysa.</exception>
    public void Start()
    {
        _listener.Start();
        _ = AcceptLoopAsync(_cts.Token);
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(ct); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { continue; }

            _ = Task.Run(() => HandleClientAsync(client, ct), ct);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using var _ = client;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ClientTimeout);
        try
        {
            var stream = client.GetStream();
            var data = await ReadRequestAsync(stream, timeout.Token);
            if (data.Length == 0) return;

            var request = RequestParser.Parse(data);
            if (request.Title is { } title)
                NotificationReceived?.Invoke(title, request.Sound);

            if (request.IsHttp)
                await WriteResponseAsync(stream, request, timeout.Token);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException)
        {
            // Bağlantı koptu / zaman aşımı: sessizce bırak.
        }
    }

    private static async Task<byte[]> ReadRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int? expectedTotal = null;

        while (buffer.Length < MaxRequestBytes)
        {
            int n;
            try { n = await stream.ReadAsync(chunk, ct); }
            catch (OperationCanceledException) { break; } // bağlantıyı açık tutan düz TCP istemcisi: elde olanı kullan
            if (n == 0) break;

            buffer.Write(chunk, 0, n);
            expectedTotal ??= RequestParser.TryGetExpectedLength(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
            if (expectedTotal is { } total && buffer.Length >= total) break;
        }
        return buffer.ToArray();
    }

    private static async Task WriteResponseAsync(NetworkStream stream, ParsedRequest req, CancellationToken ct)
    {
        var (code, reason, body) =
            req.Method == "OPTIONS" ? (204, "No Content", "")
            : req.Title is null ? (400, "Bad Request", Usage)
            : (200, "OK", "ok\n");

        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var head =
            $"HTTP/1.1 {code} {reason}\r\n" +
            "Content-Type: text/plain; charset=utf-8\r\n" +
            $"Content-Length: {bodyBytes.Length}\r\n" +
            "Access-Control-Allow-Origin: *\r\n" +
            "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
            "Access-Control-Allow-Headers: Content-Type\r\n" +
            "Connection: close\r\n\r\n";

        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct);
        await stream.WriteAsync(bodyBytes, ct);
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        _cts.Dispose();
    }
}
