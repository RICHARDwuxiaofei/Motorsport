using Nagi.Core;

namespace Nagi.Storage;

/// <summary>Called by a single background consumer. No filesystem or SQLite calls run on the poller.</summary>
public sealed class Recorder(Journal journal)
{
    private readonly List<TimedFrame> frames = new(ChunkFile.MaxRecords);
    private readonly Dictionary<string, DayActivity> activity = [];
    private long lastFlushUs, lastRawUs, lastUtc;
    private int? lastCounter;
    private LapTracker? tracker;
    private Run? run;
    public Run? Session => run;
    public int Buffered => frames.Count;
    public int Number => tracker?.Number ?? 0;
    public Route? Route => tracker?.CurrentRoute();
    public int?[]? Sectors => tracker?.Sectors;
    public long LastCommitted { get; private set; }
    public Lap? LastLap { get; private set; }
    public long Revision { get; private set; }
    public long EventsRevision { get; private set; }
    public LapEvent? LastEvent { get; private set; }

    public void Interrupt() => tracker?.Interrupt();

    public async Task AddAsync(Reading input)
    {
        var (raw, s) = input;
        if (s.Phase is Phase.Waiting or Phase.Disconnected)
        {
            await EndAsync(s.Phase.ToString());
            return;
        }
        bool newRun = run != null && (run.Info != s.Info || run.Source != raw.Source ||
            raw.MonoUs < lastRawUs || s.Completed < lastCounter || s.Phase == Phase.Replay);
        if (newRun) await EndAsync("Changed");
        if (s.Phase == Phase.Replay) return;
        if (run == null)
        {
            if (s.Phase is not (Phase.Live or Phase.Unsupported)) return;
            var id = Guid.NewGuid().ToString("N");
            run = journal.Begin(id, s.Info, raw.Source, raw.UtcMs);
            var totals = journal.Statistics(s.Info, run.Id, raw.UtcMs);
            tracker = new LapTracker(run, totals.PersonalBest, journal.Track(s.Info), totals.Challenge.Rule);
            lastFlushUs = raw.MonoUs;
            lastCounter = null;
            LastLap = null;
            LastEvent = null;
            Revision++;
        }
        var t = tracker!;
        var beforeMs = t.DriveMs;
        var beforeM = t.DistanceM;
        int beforeLaps = t.Completed.Count;
        int beforeEvents = t.Events.Count;
        frames.Add(t.Add(input, run.Frames));
        lastUtc = raw.UtcMs;
        lastRawUs = raw.MonoUs;
        lastCounter = s.Completed ?? lastCounter;
        string day = LocalDay.Of(raw.UtcMs);
        var d = activity.GetValueOrDefault(day) ?? new(day, 0, 0);
        activity[day] = new(day, d.DriveMs + t.DriveMs - beforeMs, d.DistanceM + t.DistanceM - beforeM);
        run = run with { Frames = run.Frames + 1, DriveMs = t.DriveMs, DistanceM = t.DistanceM };
        if (t.Events.Count != beforeEvents) { LastEvent = t.Events[^1]; EventsRevision++; }
        UpdateLaps(beforeLaps);
        if (frames.Count >= ChunkFile.MaxRecords || raw.MonoUs - lastFlushUs >= 2_000_000 ||
            t.Completed.Count != beforeLaps)
            await FlushAsync();
    }

    private void UpdateLaps(int from)
    {
        var t = tracker!;
        for (int i = from; i < t.Completed.Count; ++i)
        {
            var lap = t.Completed[i];
            if (lap.Verdict == Verdict.Incomplete) continue;
            LastLap = lap;
            var valid = lap.Verdict == Verdict.Valid;
            var next = run!;
            run = next with
            {
                Laps = next.Laps + 1, Valid = next.Valid + (valid ? 1 : 0),
                BestMs = valid && (next.BestMs == null || lap.TimeMs < next.BestMs) ? lap.TimeMs : next.BestMs
            };
        }
    }

    public async Task FlushAsync()
    {
        if (run == null || tracker == null || (frames.Count == 0 && run.EndMs == null)) return;
        var batch = new Batch(run, frames.ToArray(), tracker.Completed.ToArray(), tracker.Events.ToArray(),
            tracker.NewRoute, activity.Values.ToArray());
        await journal.CommitAsync(batch);
        frames.Clear();
        activity.Clear();
        tracker.Acknowledge();
        LastCommitted = lastUtc;
        lastFlushUs = lastRawUs;
        Revision++;
    }

    public async Task EndAsync(string reason)
    {
        if (run == null || tracker == null) return;
        int beforeLaps = tracker.Completed.Count;
        tracker.Finish();
        UpdateLaps(beforeLaps);
        tracker.Events.Add(new(lastUtc, reason, run.Laps + 1));
        run = run with { EndMs = lastUtc, EndReason = reason };
        await FlushAsync();
        run = null;
        tracker = null;
        lastCounter = null;
    }
}
