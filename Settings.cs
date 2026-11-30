using System.Text.Json;

namespace BildirimLambasi;

/// <summary>%APPDATA%\BildirimLambasi\settings.json içinde saklanan ayarlar.</summary>
internal sealed class Settings
{
    public int Port { get; set; } = 9998;

    /// <summary>Lambanın merkezinin ekran koordinatı (sürükleyince kaydedilir).</summary>
    public int? LampX { get; set; }
    public int? LampY { get; set; }

    // --- ses
    public bool Muted { get; set; }
    /// <summary>İsteğe bağlı .wav dosyası. Boşsa Windows'un uyarı sesi çalar.</summary>
    public string? SoundFile { get; set; }

    // --- pomodoro
    public bool PomodoroEnabled { get; set; }
    public int PomodoroWorkMinutes { get; set; } = 25;
    public int PomodoroShortBreakMinutes { get; set; } = 5;
    public int PomodoroLongBreakMinutes { get; set; } = 15;
    public int PomodoroLongBreakEvery { get; set; } = 4;
    /// <summary>Aşama bitince sonrakini kendiliğinden başlat (false: lambaya tıklayınca başlar).</summary>
    public bool PomodoroAutoStart { get; set; }

    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BildirimLambasi");
    public static string FilePath => Path.Combine(Dir, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Kayıtlı konum hâlâ bir ekranın içindeyse onu, değilse ana ekranın sağ üstünü döndürür.</summary>
    public Point ResolveLampCenter()
    {
        if (LampX is int x && LampY is int y)
        {
            var p = new Point(x, y);
            if (Screen.AllScreens.Any(s => s.WorkingArea.Contains(p)))
                return p;
        }
        return DefaultLampCenter();
    }

    public static Point DefaultLampCenter()
    {
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        return new Point(area.Right - 40, area.Top + 40);
    }
}
