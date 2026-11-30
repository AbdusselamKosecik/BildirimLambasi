using System.Net.Sockets;
using Microsoft.Win32;

namespace BildirimLambasi;

internal static class Program
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "BildirimLambasi";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, @"Local\BildirimLambasi", out bool firstInstance);
        if (!firstInstance) return;   // zaten çalışıyor

        ApplicationConfiguration.Initialize();

        var settings = Settings.Load();
        var menu = new ContextMenuStrip();
        using var form = new LampForm(settings, menu);
        using var server = new NotificationServer(settings.Port);
        using var trayIcon = CreateTrayIcon();
        using var tray = new NotifyIcon
        {
            Icon = trayIcon,
            Text = $"Bildirim Lambası — port {settings.Port}",
            ContextMenuStrip = menu,
            Visible = true,
        };

        BuildMenu(menu, form, settings, server.Port);

        // Sunucu iş parçacığından UI iş parçacığına geç.
        server.NotificationReceived += (title, sound) =>
        {
            if (form.IsHandleCreated && !form.IsDisposed)
                form.BeginInvoke(() => form.Notify(title, sound));
        };

        try
        {
            server.Start();
        }
        catch (SocketException ex)
        {
            MessageBox.Show($"{settings.Port} portu dinlenemedi:\n{ex.Message}\n\n" +
                            $"Port başka bir uygulama tarafından kullanılıyor olabilir.\n" +
                            $"Ayar dosyası: {Settings.FilePath}",
                "Bildirim Lambası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            tray.Visible = false;
            return;
        }

        Application.Run(form);
        tray.Visible = false;
    }

    private static void BuildMenu(ContextMenuStrip menu, LampForm form, Settings settings, int port)
    {
        var test = new ToolStripMenuItem("Test bildirimi", null, (_, _) => form.Notify($"Test bildirimi — {DateTime.Now:HH:mm:ss}"));
        var ack = new ToolStripMenuItem("Lambayı söndür", null, (_, _) => form.Acknowledge());

        var mute = new ToolStripMenuItem("Sessiz") { CheckOnClick = true, Checked = settings.Muted };
        mute.CheckedChanged += (_, _) => { settings.Muted = mute.Checked; settings.Save(); form.RefreshView(); };

        // --- Pomodoro alt menüsü
        var pomodoro = new ToolStripMenuItem("Pomodoro");
        var pEnabled = new ToolStripMenuItem("Aktif") { CheckOnClick = true, Checked = settings.PomodoroEnabled };
        var pToggle = new ToolStripMenuItem("Başlat / Duraklat", null, (_, _) => { form.Pomodoro.Toggle(); form.RefreshView(); });
        var pSkip = new ToolStripMenuItem("Sonraki aşamaya geç", null, (_, _) => { form.Pomodoro.Skip(); form.RefreshView(); });
        var pReset = new ToolStripMenuItem("Sıfırla", null, (_, _) => { form.Pomodoro.Reset(); form.RefreshView(); });
        var pAuto = new ToolStripMenuItem("Aşamaları otomatik başlat") { CheckOnClick = true, Checked = settings.PomodoroAutoStart };
        pAuto.CheckedChanged += (_, _) => { settings.PomodoroAutoStart = pAuto.Checked; settings.Save(); };
        var pInfo = new ToolStripMenuItem(
            $"{settings.PomodoroWorkMinutes} dk çalışma / {settings.PomodoroShortBreakMinutes} dk mola / " +
            $"her {settings.PomodoroLongBreakEvery}'te {settings.PomodoroLongBreakMinutes} dk") { Enabled = false };

        void SyncPomodoroItems()
        {
            pToggle.Enabled = pSkip.Enabled = pReset.Enabled = pEnabled.Checked;
        }
        pEnabled.CheckedChanged += (_, _) => { form.SetPomodoroEnabled(pEnabled.Checked); SyncPomodoroItems(); };
        SyncPomodoroItems();
        pomodoro.DropDownItems.AddRange([pEnabled, new ToolStripSeparator(), pToggle, pSkip, pReset,
            new ToolStripSeparator(), pAuto, pInfo]);

        var resetPos = new ToolStripMenuItem("Konumu sıfırla", null, (_, _) => form.ResetPosition());

        var autostart = new ToolStripMenuItem("Windows ile başlat") { CheckOnClick = true, Checked = IsAutostartEnabled() };
        autostart.CheckedChanged += (_, _) => SetAutostart(autostart.Checked);

        var settingsFile = new ToolStripMenuItem("Ayar dosyasını aç", null, (_, _) =>
        {
            settings.Save();
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Settings.FilePath) { UseShellExecute = true });
        });

        var portInfo = new ToolStripMenuItem($"Dinlenen port: {port}") { Enabled = false };
        var exit = new ToolStripMenuItem("Çıkış", null, (_, _) => form.Close());

        menu.Items.AddRange([test, ack, mute, new ToolStripSeparator(), pomodoro, new ToolStripSeparator(),
            resetPos, autostart, settingsFile, new ToolStripSeparator(), portInfo, exit]);
    }

    private static bool IsAutostartEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(AppName) is string;
    }

    private static void SetAutostart(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(AppName, $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue(AppName, throwOnMissingValue: false);
    }

    /// <summary>Tepsi için çalışma anında çizilen küçük kırmızı lamba simgesi.</summary>
    private static Icon CreateTrayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var body = new SolidBrush(Color.FromArgb(255, 59, 48));
            g.FillEllipse(body, 3, 3, 26, 26);
            using var shine = new SolidBrush(Color.FromArgb(120, Color.White));
            g.FillEllipse(shine, 9, 7, 9, 7);
        }
        // GetHicon'dan dönen tanıtıcıyı kopyalayıp bırakıyoruz ki sızıntı olmasın.
        var hIcon = bmp.GetHicon();
        try { return (Icon)Icon.FromHandle(hIcon).Clone(); }
        finally { DestroyIcon(hIcon); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
