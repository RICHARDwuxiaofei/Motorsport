namespace Nagi.Core;

/// <summary>Reduce an ordered series. Timer, counter and HUD can cross the line on different frames.</summary>
public sealed class LapTracker(Run run, int? personalBest = null, Route? known = null,
    ChallengeRule rule = ChallengeRule.ValidOnly)
{
    private sealed class SpanState(int number, long start, long first, bool fromLine, int? counter)
    {
        public readonly int Number = number;
        public readonly long Start = start;
        public readonly long First = first;
        public readonly bool FromLine = fromLine;
        public int? Counter = counter;
        public readonly RouteBuilder Route = new();
        public bool Invalid, Unknown, Human, Assisted, Pit, Gap, ValidSeen;
        public int Timed, MaxTimer;
        public double Distance, MaxProgress;
        public int?[] Splits = new int?[3];
    }

    private sealed record Crossing(SpanState Lap, long End, long Last, long AtUs, int? Official,
        bool Counter, bool Clock, bool Wrap, bool Jump, int? Prior);

    private SpanState? active;
    private Crossing? crossing;
    private TimedFrame? previous;
    private int? baseline = personalBest;
    private Route? cached = known;
    private bool interrupted;
    private long lastBoundary = -10_000_000;
    private long movingUs;
    public int Number => active?.Number ?? 1;
    public int?[] Sectors => active?.Splits ?? new int?[3];
    public long DriveMs => movingUs / 1000;
    public double DistanceM { get; private set; }
    public Route? NewRoute { get; private set; }
    public List<Lap> Completed { get; } = [];
    public List<LapEvent> Events { get; } = [];
    public Route CurrentRoute() => cached ?? active?.Route.Snapshot(false, run.Info.OpenRoute)
        ?? new Route([], false, run.Info.OpenRoute);

    public void Interrupt() => interrupted = true;

    public TimedFrame Add(Reading reading, long sequence)
    {
        var (r, s) = reading;
        var prior = previous?.Sample;
        if (s.Phase != Phase.Live)
        {
            if (s.Phase != prior?.Phase) Events.Add(new(r.UtcMs, s.Phase.ToString(), Number));
            if (s.Phase != Phase.Paused) interrupted = true;
            previous = new(sequence, Number, r, s);
            return previous;
        }
        active ??= new(1, r.UtcMs, sequence, AtStart(s), s.Completed);
        var a = active;
        var dt = prior?.Phase == Phase.Live ? r.MonoUs - previous!.Raw.MonoUs : 0;
        if (interrupted || dt is > 1_500_000 or < 0)
        {
            a.Gap = true;
            interrupted = false;
            Events.Add(new(r.UtcMs, "Gap", Number));
        }
        if (dt is > 0 and <= 1_500_000 && s.Speed is { } v && prior?.Speed is { } v0)
        {
            double step = (v0 + v) / 7.2 * dt / 1e6;
            if (v > 1 || v0 > 1) movingUs += dt;
            a.Distance += step;
            DistanceM += step;
        }

        bool reset = prior?.CurrentMs >= 3000 && s.CurrentMs is >= 0 and <= 1500;
        bool wrap = prior?.Progress >= .88 && s.Progress is >= 0 and <= .12;
        bool count = s.Completed > a.Counter;
        bool cooldown = r.MonoUs - lastBoundary < 2_000_000;
        if (crossing != null)
        {
            var pending = crossing;
            int? candidate = s.LastMs is > 0 ? s.LastMs : pending.Official;
            bool echo = s.Completed == pending.Lap.Counter + 1 && s.Completed != null;
            crossing = pending with
            {
                Official = candidate, Counter = pending.Counter || echo,
                Clock = pending.Clock || reset, Wrap = pending.Wrap || wrap,
                Jump = pending.Jump || s.Completed > pending.Lap.Counter + 1
            };
            if (echo) a.Counter = s.Completed;
            if (r.MonoUs - pending.AtUs >= 450_000) Resolve();
        }

        if (!cooldown && prior?.Phase == Phase.Live && (reset || count || wrap))
        {
            if (crossing != null) Resolve();
            crossing = new(a, r.UtcMs, sequence - 1, r.MonoUs, s.LastMs, count, reset, wrap,
                s.Completed > a.Counter + 1, prior.LastMs);
            lastBoundary = r.MonoUs;
            active = a = new(a.Number + 1, r.UtcMs, sequence, true, s.Completed);
            Events.Add(new(r.UtcMs, "Line", Number));
        }
        else if (cooldown && count)
        {
            a.Counter = s.Completed;
        }
        else if (prior?.Phase == Phase.Live && !cooldown)
        {
            if (s.CurrentMs + 1000 < prior.CurrentMs || s.CurrentMs - prior.CurrentMs > dt / 1000 + 1800 ||
                s.Completed < prior.Completed || Math.Abs((s.Progress - prior.Progress) ?? 0) >
                    Math.Max(.085, (dt / 1e6 * 220 + 50) / (run.Info.TrackLengthM ?? 4000)))
                a.Gap = true;
        }
        if (prior?.Phase != Phase.Live) Events.Add(new(r.UtcMs, "Live", Number));
        if (prior?.InPit != s.InPit && s.InPit is { } pit) Events.Add(new(r.UtcMs, pit ? "PitIn" : "PitOut", Number));
        if (s.TyresOut >= 3 && prior?.TyresOut is not >= 3) Events.Add(new(r.UtcMs, "TrackLimits", Number));
        if (s.Damage is { } now && prior?.Damage is { } before &&
            now.Zip(before).Any(x => x.First > x.Second + .01)) Events.Add(new(r.UtcMs, "Damage", Number));

        // Wait for the timer to follow a counter-first update. Never carry the previous
        // lap's invalid bit or maximum timer into the newly started lap.
        bool oldTimer = crossing is { Clock: false } && s.CurrentMs > 1500;
        if (!oldTimer)
        {
            a.Human |= s.PlayerControlled == true;
            a.Assisted |= s.PlayerControlled == false;
            a.Pit |= s.InPit == true || s.InPitBox == true;
            if (s.CurrentMs is > 0)
            {
                a.MaxTimer = Math.Max(a.MaxTimer, s.CurrentMs.Value);
                a.Timed++;
                a.ValidSeen |= s.LapValid == true;
                a.Invalid |= s.LapValid == false;
                a.Unknown |= s.LapValid == null;
            }
            if (s.Progress is double p && !(cooldown && p > .88))
                a.MaxProgress = Math.Max(a.MaxProgress, p);
            if (s.SplitsMs is { Length: > 0 } && !cooldown)
                for (int i = 0; i < Math.Min(3, s.SplitsMs.Length); i++)
                    if (s.SplitsMs[i] is > 0) a.Splits[i] = s.SplitsMs[i];
            a.Route.Add(s, r.MonoUs);
        }

        previous = new(sequence, a.Number, r, s);
        return previous;
    }

    private static bool AtStart(Sample s) => (s.CurrentMs is >= 0 and <= 1200 && s.Progress is >= 0 and <= .025)
        || (s.CurrentMs is >= 0 and <= 150 && s.Progress == null);

    private void Resolve()
    {
        var b = crossing!;
        crossing = null;
        var a = b.Lap;
        var meters = run.Info.TrackLengthM;
        bool distance = meters is > 100 && a.Distance >= .82 * meters && a.Distance <= 1.24 * meters;
        bool complete = a.FromLine && !a.Pit && !a.Assisted && !a.Gap && !b.Jump && !a.Route.Discontinuous &&
            a.Timed >= 10 && (a.MaxProgress >= .94 && b.Wrap || distance);
        bool coherent = b.Official is > 0 && Math.Abs(b.Official.Value - a.MaxTimer) <= 1500 &&
            (b.Official != b.Prior || Math.Abs(b.Official.Value - a.MaxTimer) <= 180);
        var (verdict, reason) = a.Assisted ? (Verdict.Incomplete, "NotPlayer")
            : a.Pit ? (Verdict.Incomplete, "Pit")
            : !a.FromLine ? (Verdict.Incomplete, "JoinedMidLap")
            : a.Gap || b.Jump || a.Route.Discontinuous ? (Verdict.Pending, "Discontinuity")
            : !complete ? (Verdict.Pending, "Coverage")
            : !coherent || !b.Counter || !b.Clock ? (Verdict.Pending, "UnconfirmedFinish")
            : !a.Human ? (Verdict.Pending, "UnknownValidity")
            : a.Invalid ? (Verdict.Invalid, "GameInvalid")
            : !a.ValidSeen || a.Unknown ? (Verdict.Pending, "UnknownValidity")
            : (Verdict.Valid, "GameConfirmed");
        int? time = coherent ? b.Official : null;
        if (time != null && a.Splits is [> 0, > 0, null] && time > a.Splits[0] + a.Splits[1])
            a.Splits[2] = time - a.Splits[0] - a.Splits[1];
        if (a.Splits.All(t => t != null) && Math.Abs((a.Splits.Sum() - time) ?? 0) > 50)
            a.Splits = new int?[3];
        bool fullLap = complete && coherent && b.Counter && b.Clock && a.Human && time is > 0;
        bool eligible = run.Mode == CaptureMode.Practice && run.Source == Wire.Evo &&
            run.Challenge && ChallengeRules.Eligible(run.Info);
        bool credit = eligible && (verdict == Verdict.Valid ||
            (rule == ChallengeRule.Completed && verdict == Verdict.Invalid && fullLap));
        Completed.Add(new($"{run.Id}-{a.Number}", run.Id, a.Number, a.Start, b.End,
            time, verdict, reason, a.Splits, time - baseline, credit, a.First, b.Last, fullLap));
        if (verdict == Verdict.Valid && (baseline == null || time < baseline)) baseline = time;
        if (complete && a.Route.Count >= 20 && cached?.Complete != true)
            NewRoute = cached = a.Route.Snapshot(true, run.Info.OpenRoute);
    }

    public void Finish()
    {
        if (crossing != null) Resolve();
        if (active is { } a && previous is { } last && last.Sequence >= a.First)
        {
            if (run.Info.OpenRoute && a.Route.Count > 1 && !a.Route.Discontinuous)
                NewRoute = cached = a.Route.Snapshot(false, true);
            Completed.Add(new($"{run.Id}-{a.Number}", run.Id, a.Number, a.Start, last.Raw.UtcMs, null,
                Verdict.Incomplete, "SessionEnd", a.Splits, null, false, a.First, last.Sequence));
            active = null;
        }
    }

    public void Acknowledge()
    {
        Completed.Clear();
        Events.Clear();
        NewRoute = null;
    }
}
