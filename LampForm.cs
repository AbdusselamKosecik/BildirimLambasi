using System.Drawing.Drawing2D;
using System.Media;

namespace BildirimLambasi;

/// <summary>
/// Her zaman üstte duran küçük yuvarlak lamba.
///  - Bildirim gelince kırmızı yanıp söner, başlığı yanında gösterir, (sessiz değilse) ses çalar.
///  - Sol tık: bildirim varsa söndürür; yoksa ve Pomodoro açıksa sayacı başlatır/duraklatır.
///  - Sürükle: taşır (konum kaydedilir). Sağ tık: menü.
/// </summary>
internal sealed class LampForm : Form
{
    private static readonly Color IdleColor = Color.FromArgb(46, 125, 50);    // dinliyor: sakin yeşil
    private static readonly Color OnColor = Color.FromArgb(255, 59, 48);      // uyarı: parlak kırmızı
    private static readonly Color OffColor = Color.FromArgb(90, 20, 16);      // uyarı: sönük kırmızı
    private static readonly Color WorkColor = Color.FromArgb(255, 145, 0);    // pomodoro çalışma: turuncu
    private static readonly Color BreakColor = Color.FromArgb(38, 166, 154);  // pomodoro mola: camgöbeği
    private static readonly Color PanelColor = Color.FromArgb(30, 30, 30);

    private readonly Settings _settings;
    private readonly PomodoroTimer _pomodoro;
    private readonly System.Windows.Forms.Timer _blinkTimer = new() { Interval = 500 };
    private readonly System.Windows.Forms.Timer _pomodoroTimer = new() { Interval = 1000 };
    private readonly ToolTip _toolTip = new();
    private readonly List<string> _pending = [];

    private Point _lampCenter;          // lambanın ekran koordinatındaki merkezi
    private bool _growLeft;             // ekranın sağ yarısındaysa metin sola doğru açılır
    private bool _blinkOn;

    private bool _mouseDown;
    private bool _dragging;
    private Point _mouseDownScreen;
    private Point _lampCenterAtMouseDown;

    public LampForm(Settings settings, ContextMenuStrip menu)
    {
        _settings = settings;
        _pomodoro = new PomodoroTimer(settings);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = PanelColor;
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        DoubleBuffered = true;
        ContextMenuStrip = menu;
        Text = "Bildirim Lambası";

        _blinkTimer.Tick += (_, _) => { _blinkOn = !_blinkOn; Invalidate(); };
        _pomodoroTimer.Tick += (_, _) => { _pomodoro.Tick(); RefreshView(); };
        _pomodoro.PhaseCompleted += (finished, next) =>
            Notify($"🍅 {PomodoroTimer.PhaseName(finished)} bitti → {PomodoroTimer.PhaseName(next)}");

        if (settings.PomodoroEnabled) _pomodoroTimer.Start();

        _lampCenter = settings.ResolveLampCenter();
        RefreshView();
    }

    // Alt+Tab listesinde görünmesin.
    protected override CreateParams CreateParams
    {
        get
        {
            const int WS_EX_TOOLWINDOW = 0x80;
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    // Bildirim gelince odak çalmasın.
    protected override bool ShowWithoutActivation => true;

    public PomodoroTimer Pomodoro => _pomodoro;
    private bool Alerting => _pending.Count > 0;
    private bool ShowPomodoro => _settings.PomodoroEnabled && !Alerting;

    private int Pad => LogicalToDeviceUnits(6);
    private int LampSize => LogicalToDeviceUnits(22);
    private int MaxTextWidth => LogicalToDeviceUnits(360);
    private int BarHeight => LampSize + Pad * 2;

    private string DisplayText
    {
        get
        {
            if (Alerting)
                return _pending.Count == 1 ? _pending[0] : $"{_pending[^1]}   (+{_pending.Count - 1})";
            if (ShowPomodoro)
            {
                var r = _pomodoro.Remaining;
                var icon = _pomodoro.Running ? "▶" : "⏸";
                return $"{icon} {(int)r.TotalMinutes:00}:{r.Seconds:00}  {PomodoroTimer.PhaseName(_pomodoro.Phase)}";
            }
            return "";
        }
    }

    // ---------------------------------------------------------------- bildirim

    public void Notify(string title, bool? sound = null)
    {
        _pending.Add(title);
        _blinkOn = true;
        _blinkTimer.Start();
        TopMost = true;
        BringToFront();
        RefreshView();

        if (!_settings.Muted && sound != false) PlaySound();
    }

    /// <summary>Lambayı söndürür: yanıp sönme durur, başlık gizlenir (son başlık ipucunda kalır).</summary>
    public void Acknowledge()
    {
        if (!Alerting) return;
        _toolTip.SetToolTip(this, _pending[^1]);
        _pending.Clear();
        _blinkTimer.Stop();
        _blinkOn = false;
        RefreshView();
    }

    private void PlaySound()
    {
        try
        {
            if (_settings.SoundFile is { Length: > 0 } file && File.Exists(file))
                new SoundPlayer(file).Play();   // asenkron çalar
            else
                SystemSounds.Exclamation.Play();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException) { SystemSounds.Beep.Play(); }
    }

    public void SetPomodoroEnabled(bool enabled)
    {
        _settings.PomodoroEnabled = enabled;
        _settings.Save();
        if (enabled) _pomodoroTimer.Start();
        else { _pomodoro.Pause(); _pomodoroTimer.Stop(); }
        RefreshView();
    }

    /// <summary>Menüden Pomodoro komutu çalıştırıldıktan sonra görünümü tazelemek için.</summary>
    public void RefreshView()
    {
        ApplyLayout();
        Invalidate();
    }

    public void ResetPosition()
    {
        _lampCenter = Settings.DefaultLampCenter();
        RefreshView();
        SavePosition();
    }

    // ---------------------------------------------------------------- yerleşim

    /// <summary>Boyutu, konumu ve yuvarlak kenarlı bölgeyi duruma göre yeniden hesaplar.</summary>
    private void ApplyLayout()
    {
        int h = BarHeight;
        int w = h;
        var text = DisplayText;
        if (text.Length > 0)
        {
            int textW = Math.Min(TextRenderer.MeasureText(text, Font).Width, MaxTextWidth);
            w = h + textW + h / 2;
        }

        if (!_dragging)
        {
            var area = Screen.FromPoint(_lampCenter).WorkingArea;
            _growLeft = _lampCenter.X > area.Left + area.Width / 2;
        }

        int left = _growLeft ? _lampCenter.X + h / 2 - w : _lampCenter.X - h / 2;
        var bounds = new Rectangle(left, _lampCenter.Y - h / 2, w, h);
        bool resized = bounds.Size != Size || Region is null;
        if (bounds != Bounds) Bounds = bounds;

        if (resized)
        {
            using var path = RoundedRect(new Rectangle(0, 0, w, h), h / 2);
            var old = Region;
            Region = new Region(path);
            old?.Dispose();
        }
    }

    private Rectangle LampRect()
    {
        int h = BarHeight;
        int cx = _growLeft && ClientSize.Width > h ? ClientSize.Width - h / 2 : h / 2;
        return new Rectangle(cx - LampSize / 2, h / 2 - LampSize / 2, LampSize, LampSize);
    }

    private Rectangle TextRect()
    {
        int h = BarHeight;
        int x = _growLeft ? h / 2 : h;
        return new Rectangle(x, 0, ClientSize.Width - h - h / 2, h);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        Region = null;
        RefreshView();
    }

    // ---------------------------------------------------------------- çizim

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var lamp = LampRect();
        Color core;
        if (Alerting) core = _blinkOn ? OnColor : OffColor;
        else if (ShowPomodoro) core = _pomodoro.Phase == PomodoroPhase.Work ? WorkColor : BreakColor;
        else core = IdleColor;

        if (Alerting && _blinkOn)
        {
            using var glow = new SolidBrush(Color.FromArgb(80, OnColor));
            g.FillEllipse(glow, Rectangle.Inflate(lamp, Pad - 2, Pad - 2));
        }

        // Pomodoro ilerleme halkası
        if (ShowPomodoro)
        {
            var ring = Rectangle.Inflate(lamp, Pad / 2 + 1, Pad / 2 + 1);
            using var track = new Pen(Color.FromArgb(60, Color.White), LogicalToDeviceUnits(2));
            using var bar = new Pen(core, LogicalToDeviceUnits(2));
            g.DrawEllipse(track, ring);
            float sweep = (float)(360 * Math.Clamp(_pomodoro.Progress, 0, 1));
            if (sweep > 0) g.DrawArc(bar, ring, -90, sweep);
        }

        using (var body = new SolidBrush(ShowPomodoro && !_pomodoro.Running ? Dim(core) : core))
            g.FillEllipse(body, lamp);

        // camsı parlama
        var shine = new Rectangle(lamp.X + LampSize / 5, lamp.Y + LampSize / 7, LampSize / 3, LampSize / 4);
        using (var hl = new SolidBrush(Color.FromArgb(110, Color.White)))
            g.FillEllipse(hl, shine);

        // Sessizdeyken lambanın üstünde küçük çapraz çizgi
        if (_settings.Muted)
        {
            using var slash = new Pen(Color.FromArgb(200, Color.White), LogicalToDeviceUnits(2));
            g.DrawLine(slash, lamp.Left + 3, lamp.Bottom - 3, lamp.Right - 3, lamp.Top + 3);
        }

        var text = DisplayText;
        if (text.Length > 0)
        {
            TextRenderer.DrawText(g, text, Font, TextRect(), ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    private static Color Dim(Color c) => Color.FromArgb(c.R * 55 / 100, c.G * 55 / 100, c.B * 55 / 100);

    private static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // ---------------------------------------------------------------- fare

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        _mouseDown = true;
        _dragging = false;
        _mouseDownScreen = Cursor.Position;
        _lampCenterAtMouseDown = _lampCenter;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_mouseDown) return;

        var p = Cursor.Position;
        int dx = p.X - _mouseDownScreen.X, dy = p.Y - _mouseDownScreen.Y;
        var drag = SystemInformation.DragSize;
        if (!_dragging && (Math.Abs(dx) >= drag.Width || Math.Abs(dy) >= drag.Height))
            _dragging = true;

        if (_dragging)
        {
            _lampCenter = new Point(_lampCenterAtMouseDown.X + dx, _lampCenterAtMouseDown.Y + dy);
            ApplyLayout();   // sürüklerken metnin yönü sabit kalır
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !_mouseDown) return;
        _mouseDown = false;

        if (_dragging)
        {
            _dragging = false;
            RefreshView();   // ekranın diğer yarısına geçtiyse metnin yönünü güncelle
            SavePosition();
        }
        else if (Alerting)
        {
            Acknowledge();
        }
        else if (_settings.PomodoroEnabled)
        {
            _pomodoro.Toggle();
            RefreshView();
        }
    }

    // Kapanırken (Çıkış, oturum kapatma, kapatma) son konumu da yaz.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SavePosition();
        base.OnFormClosing(e);
    }

    private void SavePosition()
    {
        _settings.LampX = _lampCenter.X;
        _settings.LampY = _lampCenter.Y;
        _settings.Save();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _blinkTimer.Dispose();
            _pomodoroTimer.Dispose();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
