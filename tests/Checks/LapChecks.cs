using Nagi.Core;
using Nagi.GameAdapters;
using static Nagi.Checks.Test;

namespace Nagi.Checks;

internal static class LapChecks
{
    public static Run Session(CaptureMode mode = CaptureMode.Practice, bool armed = true, string source = Wire.Evo)
        => new(Guid.NewGuid().ToString("N"), Kunos.Decode(Synthetic.Evo()).Info, source, mode, 0, armed);

    private static LapTracker Drive(Func<int, Sample, Sample>? change = null, Run? session = null, int first = 0)
    {
        session ??= Session();
        var tracker = new LapTracker(session, 12100);
        for (int i = first; i <= 130; ++i)
        {
            double progress = i % 120 / 120d;
            double angle = Math.Tau * progress;
            var s = new Sample(session.Info, Phase.Live)
            {
                Progress = progress, Speed = 180, CurrentMs = i % 120 * 100,
                LastMs = i >= 120 ? 12000 : null, LapValid = true, PlayerControlled = true,
                Completed = i / 120, Location = new Position(100 * Math.Cos(angle), 1, 100 * Math.Sin(angle), "Test"),
                SplitsMs = [i >= 40 ? 4000 : null, i >= 80 ? 3900 : null, null]
            };
            if (change != null) s = change(i, s);
            var r = new Snapshot(100 * i, 100000 * i, session.Source, [], [], []);
            tracker.Add(new(r, s), i - first);
        }
        tracker.Finish();
        return tracker;
    }

    public static void All()
    {
        Run("Finish, previous PB delta, three splits and a world map", () =>
        {
            var t = Drive();
            Equal(2, t.Completed.Count);
            var first = t.Completed[0];
            Equal(Verdict.Valid, first.Verdict);
            Is(first.Credited, "valid challenge lap");
            Equal(-100, first.DeltaMs); Equal(4100, first.Sectors[2]);
            Equal(Verdict.Incomplete, t.Completed[1].Verdict);
            Is(t.NewRoute is { Complete: true, Points.Length: > 80 }, "route needs full lap");
            Equal(13000L, t.DriveMs); Equal(650d, t.DistanceM);
        });
        Run("Delayed counter and timer echoes each yield one lap", () =>
        {
            var late = Drive((i, s) => i is 120 or 121 ? s with { Completed = 0, LastMs = null } : s);
            var early = Drive((i, s) => i is 119 ? s with { Completed = 1 } : s);
            Equal(1, early.Completed.Count(l => l.Credited));
            Equal(1, late.Completed.Count(l => l.Credited));
            Equal(2, late.Completed.Count);
            Is(!Drive((_, s) => s with { Completed = 0 }).Completed.Any(x => x.Credited), "no counter");
        });
        Run("Invalidity is latched before crossing and survives valid next frame", () =>
        {
            var t = Drive((i, s) => i == 39 ? s with { LapValid = false } : s);
            Equal(Verdict.Invalid, t.Completed.First().Verdict);
            Equal(12000, t.Completed.First().TimeMs);
            Is(!t.Completed.Any(l => l.Credited), "invalid credit");
            var unknown = Drive((_, s) => s with { LapValid = null });
            Equal(Verdict.Pending, unknown.Completed[0].Verdict);
        });
        Run("Unknown, gap, pit, teleport, AI, replay, stale last time and counter jump", () =>
        {
            foreach (var f in new Func<int, Sample, Sample>[]
            {
                (i,s) => i == 50 ? s with { LapValid = null } : s,
                (i,s) => i == 50 ? s with { Phase = Phase.Disconnected } : s,
                (i,s) => i == 50 ? s with { InPit = true } : s,
                (i,s) => i == 50 ? s with { Location = new(8000, 0, 1, "Test") } : s,
                (i,s) => i == 50 ? s with { PlayerControlled = false } : s,
                (i,s) => i == 50 ? s with { Phase = Phase.Replay } : s,
                (_,s) => s with { LastMs = 50000 },
                (_,s) => s with { Completed = s.Completed * 2 },
                (_,s) => s with { PlayerControlled = null },
                (i,s) => i == 50 ? s with { Progress = .8 } : s
            })
                Is(!Drive(f).Completed.Any(l => l.Credited), "unsafe credit");
            Is(!Drive(first: 15).Completed.Any(l => l.Credited), "partial lap");
        });
        Run("Test drive, recording playback, bridge and demo never reach challenge", () =>
        {
            foreach (var run in new[] { Session(armed: false), Session(CaptureMode.Demo),
                Session(CaptureMode.Replay), Session(source: Wire.Bridge), Session(source: Wire.Demo) })
                Is(!Drive(session: run).Completed.Any(l => l.Credited), "source isolation");
        });
        Run("Retain completed invalid laps for training without granting official credit", () =>
        {
            var cutCompleted = Drive((i, s) => i == 39 ? s with { LapValid = false } : s);
            Equal(Verdict.Invalid, cutCompleted.Completed[0].Verdict);
            Equal(12000, cutCompleted.Completed[0].TimeMs);
            Is(cutCompleted.Completed[0].FullLap, "completed rule preserves full lap flag");
            Is(!cutCompleted.Completed[0].Credited, "no credit for game-invalid laps");

            var outLap = Drive((i, s) => i < 5 ? s with { InPit = true, LapValid = false } : s);
            Equal(Verdict.Incomplete, outLap.Completed[0].Verdict);
            Equal("Pit", outLap.Completed[0].Reason);
            Is(!outLap.Completed[0].FullLap && !outLap.Completed[0].Credited, "out-lap with pit never credited");

            foreach (var f in new Func<int, Sample, Sample>[]
            {
                (i,s) => i == 50 ? s with { Phase = Phase.Disconnected } : s,
                (i,s) => i == 50 ? s with { InPit = true } : s,
                (i,s) => i == 50 ? s with { Location = new(8000, 0, 1, "Test") } : s,
                (i,s) => i == 50 ? s with { PlayerControlled = false } : s,
                (i,s) => i == 50 ? s with { Phase = Phase.Replay } : s
            })
                Is(!Drive(f).Completed.Any(l => l.Credited), "unsafe completed credit");
            Is(!Drive(first: 15).Completed.Any(l => l.Credited), "partial completed lap");
            foreach (var run in new[] { Session(armed: false), Session(CaptureMode.Demo),
                Session(CaptureMode.Replay), Session(source: Wire.Bridge) })
                Is(!Drive((i, s) => i == 39 ? s with { LapValid = false } : s, run)
                    .Completed.Any(l => l.Credited), "isolated completed rule");
        });
        Run("Challenge preflight checks source, exact GP length, class and the current recording", () =>
        {
            var run = Session();
            var info = run.Info;
            ChallengeEntry Check(Run r, Phase phase = Phase.Live, bool recording = true) =>
                ChallengeRules.Entry(r.Mode, r, phase, recording, r.Info, r.Source);
            Equal(ChallengeEntry.Active, Check(run));
            Equal(ChallengeEntry.Practice, Check(run with { Challenge = false }));
            Equal(ChallengeEntry.Isolated, Check(Session(CaptureMode.Replay)));
            Equal(ChallengeEntry.WrongSource, Check(Session(source: Wire.Bridge)));
            Equal(ChallengeEntry.WrongCar, Check(run with { Info = info with { Car = "Huracan Super Trofeo EVO2" } }));
            Equal(ChallengeEntry.WrongLayout, Check(run with { Info = info with { Layout = "Nordschleife" } }));
            foreach (var m in new double?[] { null, double.NaN, 4999, 5301 })
                Is(!ChallengeRules.Eligible(info with { TrackLengthM = m }), "missing or incorrect GP length");
            Equal(ChallengeEntry.Waiting, Check(run, Phase.Disconnected));
            Equal(ChallengeEntry.NoSignal, Check(run, Phase.Stale));
            Equal(ChallengeEntry.NoSignal, Check(run, recording: false));
            Equal(ChallengeEntry.NoSignal, ChallengeRules.Entry(CaptureMode.Practice, run,
                Phase.Live, true, info with { Car = "Other" }, Wire.Evo));
        });
    }
}
