namespace Nagi.Core;

public sealed record Run(string Id, SessionInfo Info, string Source, CaptureMode Mode, long StartMs,
    bool Challenge, long? EndMs = null, long DriveMs = 0, double DistanceM = 0, long Frames = 0,
    int Laps = 0, int Valid = 0, int? BestMs = null, string? EndReason = null);

public sealed record Lap(string Id, string RunId, int Number, long StartMs, long EndMs, int? TimeMs,
    Verdict Verdict, string Reason, int?[] Sectors, int? DeltaMs, bool Credited, long FromFrame, long ToFrame,
    bool FullLap = false);
public sealed record LapEvent(long UtcMs, string Kind, int Lap, string? Detail = null);
public sealed record LapPeer(string Id, string RunId, int Number, long EndMs, int TimeMs, Verdict Verdict,
    bool SameSession, bool IsBest);
public sealed record ProgressionPoint(string Id, string RunId, int Number, long EndMs, int TimeMs, Verdict Verdict,
    string Game, string? Car, string? Track, string? Layout);
public sealed record RoutePoint(double X, double Z, double? Progress, int? Sector);
public sealed record Route(RoutePoint[] Points, bool Complete, bool Open);
public sealed record TimedFrame(long Sequence, int Lap, Snapshot Raw, Sample Sample);
public sealed record Challenge(bool Created = false, bool Armed = false, int Count = 0, int? BestMs = null,
    int Target = ChallengeRules.Target, ChallengeRule Rule = ChallengeRule.ValidOnly,
    int ValidCount = 0, int CompletedCount = 0, int? CompletedBestMs = null);
public sealed record Totals(int Laps, int Valid, double DistanceM, long DriveMs);
public sealed record Statistics(Totals Today, Totals Total, int? TodayBest, int? PersonalBest, int? SessionBest,
    int? Last, int? LastDelta, int?[] SectorBest, int?[] LastSectors, int? Theoretical, Challenge Challenge);
public sealed record DayActivity(string Day, long DriveMs, double DistanceM);
public sealed record Batch(Run Run, TimedFrame[] Frames, Lap[] Laps, LapEvent[] Events, Route? Route,
    DayActivity[] Activity);

public static class LocalDay
{
    public static string Of(long utcMs) =>
        DateTimeOffset.FromUnixTimeMilliseconds(utcMs).LocalDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
