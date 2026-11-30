namespace BildirimLambasi;

internal enum PomodoroPhase { Work, ShortBreak, LongBreak }

/// <summary>
/// UI'dan bağımsız Pomodoro mantığı. Kalan süreyi saymak yerine bitiş anını (duvar saati)
/// tutar; böylece timer gecikmeleri veya bilgisayarın uykuya geçmesi sayacı kaydırmaz.
/// </summary>
internal sealed class PomodoroTimer
{
    private readonly Settings _s;
    private DateTime _endsAtUtc;

    public PomodoroPhase Phase { get; private set; } = PomodoroPhase.Work;
    public TimeSpan Remaining { get; private set; }
    public bool Running { get; private set; }
    public int CompletedWork { get; private set; }

    /// <summary>Bir aşama süresi dolunca: (biten aşama, sıradaki aşama).</summary>
    public event Action<PomodoroPhase, PomodoroPhase>? PhaseCompleted;

    public PomodoroTimer(Settings settings)
    {
        _s = settings;
        Remaining = Duration(Phase);
    }

    public TimeSpan Duration(PomodoroPhase p) => TimeSpan.FromMinutes(Math.Max(1, p switch
    {
        PomodoroPhase.Work => _s.PomodoroWorkMinutes,
        PomodoroPhase.ShortBreak => _s.PomodoroShortBreakMinutes,
        _ => _s.PomodoroLongBreakMinutes,
    }));

    /// <summary>0..1 arası ilerleme (lambanın etrafındaki halka için).</summary>
    public double Progress => 1 - Remaining.TotalSeconds / Duration(Phase).TotalSeconds;

    public static string PhaseName(PomodoroPhase p) => p switch
    {
        PomodoroPhase.Work => "Çalışma",
        PomodoroPhase.ShortBreak => "Mola",
        _ => "Uzun mola",
    };

    public void Start()
    {
        if (Running) return;
        _endsAtUtc = DateTime.UtcNow + Remaining;
        Running = true;
    }

    public void Pause()
    {
        if (!Running) return;
        Remaining = Left();
        Running = false;
    }

    public void Toggle() { if (Running) Pause(); else Start(); }

    public void Reset()
    {
        Running = false;
        Phase = PomodoroPhase.Work;
        CompletedWork = 0;
        Remaining = Duration(Phase);
    }

    /// <summary>Aşamayı atla (sayılmaz, bildirim üretmez).</summary>
    public void Skip() => Advance(completed: false);

    /// <summary>Saniyede bir çağrılır.</summary>
    public void Tick()
    {
        if (!Running) return;
        Remaining = Left();
        if (Remaining == TimeSpan.Zero) Advance(completed: true);
    }

    private TimeSpan Left()
    {
        var left = _endsAtUtc - DateTime.UtcNow;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    private void Advance(bool completed)
    {
        var finished = Phase;
        bool wasRunning = Running;

        if (finished == PomodoroPhase.Work)
        {
            if (completed) CompletedWork++;
            int every = Math.Max(1, _s.PomodoroLongBreakEvery);
            Phase = completed && CompletedWork % every == 0 ? PomodoroPhase.LongBreak : PomodoroPhase.ShortBreak;
        }
        else
        {
            Phase = PomodoroPhase.Work;
        }

        Remaining = Duration(Phase);
        Running = false;
        if (wasRunning && (_s.PomodoroAutoStart || !completed)) Start();

        if (completed) PhaseCompleted?.Invoke(finished, Phase);
    }
}
