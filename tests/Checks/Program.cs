using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;
using System.Text;
using Nagi.Checks;
using Nagi.Core;
using Nagi.GameAdapters;
using static Nagi.Checks.Test;
using static Nagi.Checks.Synthetic;

Run("EVO input, wheel, timing and selected player", () =>
{
    var s = Kunos.Decode(Evo());
    Equal(Phase.Live, s.Phase); Equal(188.25, s.Speed); Equal(7450, s.Rpm); Equal(4, s.Gear);
    Equal(.75, s.Throttle); Equal(.125, s.Brake); Equal(.5, s.Clutch); Equal(.125, s.Handbrake);
    Is(Math.Abs(s.Steer!.Value - 90) < .001, "steering units");
    Equal(3, s.Tc); Equal(5, s.Abs); Equal(91.0, s.TyreCore![0]);
    Equal(45234, s.CurrentMs); Equal(118025, s.LastMs); Equal(117223, s.BestMs); Equal(116045, s.IdealMs);
    Equal(-90, s.DeltaMs); Equal(true, s.LapValid); Equal(2, s.Completed);
    Equal(new Position(12, 24, -14, "Player"), s.Location);
    Equal(true, s.PlayerControlled);
    Is(ChallengeRules.Eligible(s.Info), "canonical GP");
});

Run("EVO graphics fallbacks cover steer_degrees, SMEvoTyreState and lap_length_km", () =>
{
    var r = Evo();
    F(r.Physics, 24, -0.5f); // Normalized steering input
    I(r.Graphics, 156, -225); // Actual signed steer_degrees
    Array.Clear(r.Physics, 88, 16); // Clear physics tyre pressures
    Array.Clear(r.Physics, 152, 16); // Clear physics tyre core temps
    Array.Clear(r.Physics, 348, 16); // Clear physics brake temps
    Array.Clear(r.Static, 204, 4); // Clear static track length
    for (int i = 0; i < 4; i++)
    {
        F(r.Graphics, 220 + i * 256 + 8, 27.2f + i * 0.1f);
        F(r.Graphics, 220 + i * 256 + 12, 88.0f + i);
        F(r.Graphics, 220 + i * 256 + 16, 410.0f + i * 10);
    }
    F(r.Graphics, 2560, 5.148f); // session_state.lap_length_km
    var s = Kunos.Decode(r);
    Equal(-225.0, s.Steer);
    Is(Math.Abs(s.Pressure![0]!.Value - 27.2) < 0.01, "graphics tyre pressure fallback");
    Is(Math.Abs(s.TyreCore![2]!.Value - 90.0) < 0.01, "graphics tyre temp fallback");
    Is(Math.Abs(s.BrakeTemp![3]!.Value - 440.0) < 0.01, "graphics brake temp fallback");
    Is(Math.Abs(s.Info.TrackLengthM!.Value - 5148.0) < 0.1, "graphics lap_length_km fallback");
    Is(ChallengeRules.Eligible(s.Info), "fallback length still matches GP");
});

Run("EVO paused zeroed physics preserves graphics gear/speed/rpm and detects TC/ABS", () =>
{
    var r = Evo();
    I(r.Graphics, 4, 3); // AC_PAUSE
    I(r.Physics, 16, 0); // EVO zeros physics gear while paused
    F(r.Physics, 28, 0); // EVO zeros physics speed while paused
    I(r.Physics, 20, 0); // EVO zeros physics rpm while paused
    r.Graphics[68] = 4; r.Graphics[69] = 0; // g.gear_int = 4 (3rd gear)
    r.Graphics[58] = 112; r.Graphics[59] = 0; // g.display_speed_kmh = 112
    r.Graphics[40] = 0x98; r.Graphics[41] = 0x1A; // g.rpm = 6808
    var paused = Kunos.Decode(r);
    Equal(Phase.Paused, paused.Phase);
    Equal(3, paused.Gear); // NOT -1 (R)!
    Equal(112.0, paused.Speed);
    Equal(6808, paused.Rpm);

    I(r.Graphics, 4, 2); // AC_LIVE
    I(r.Physics, 16, 0); r.Graphics[68] = 0; // Real reverse: both 0
    Equal(-1, Kunos.Decode(r).Gear);
    I(r.Physics, 672, 0); I(r.Physics, 676, 0);
    F(r.Physics, 204, 0.45f); F(r.Physics, 252, 0.8f);
    var aids = Kunos.Decode(r);
    Equal(true, aids.TcActive);
    Equal(true, aids.AbsActive);
});

Run("Reject unknown, non-finite, observer, damaged and missing data", () =>
{
    var r = Evo();
    F(r.Physics, 4, float.NaN); I(r.Physics, 20, 1000000); r.Graphics[8] = 9;
    r.Graphics[3121] = 4; r.Graphics[3956] = 0;
    var s = Kunos.Decode(r);
    Is(s.Rpm == null && s.Throttle == null && s.LapValid == null && s.Location == null &&
        s.Wear == null && s.PlayerControlled == false, "no invented defaults");
    r.Graphics[3121] = 1; r.Graphics[2849] = 1;
    Equal(false, Kunos.Decode(r).LapValid);
    Equal(Phase.Unsupported, Kunos.Decode(r with { Graphics = r.Graphics[..64] }).Phase);
    Throws<InvalidDataException>(() => Kunos.Decode(r with { Physics = [] }));
    I(r.Graphics, 4, 1); Equal(Phase.Replay, Kunos.Decode(r).Phase);
    I(r.Graphics, 4, 3); Equal(Phase.Paused, Kunos.Decode(r).Phase);
});

Run("Four world contact points, no arbitrary opponent fallback", () =>
{
    var r = Evo(); r.Graphics[3956] = 0;
    for (int i = 0; i < 4; i++)
    {
        F(r.Physics, 420 + i * 12, 23 + (i % 2) * 2);
        F(r.Physics, 428 + i * 12, 6 + (i / 2) * 3);
    }
    Equal(new Position(24, 0, 7.5, "Contacts"), Kunos.Decode(r).Location);
    F(r.Physics, 420, 9999);
    Is(Kunos.Decode(r).Location == null, "incoherent footprint");
});

Run("Classic AC has its own UTF-16 and timing layout", () =>
{
    var p = Evo().Physics; var g = new byte[300]; var s = new byte[620];
    I(g, 4, 2); I(g, 132, 7); I(g, 140, 12345); F(g, 248, .25f); F(g, 252, 18);
    Encoding.Unicode.GetBytes("GT").CopyTo(s, 68);
    Encoding.Unicode.GetBytes("Ring").CopyTo(s, 134);
    Encoding.Unicode.GetBytes("GP").CopyTo(s, 524);
    var f = Kunos.Decode(new(0, 0, Wire.Ac, p, g, s));
    Equal("Ring", f.Info.Track); Equal("GP", f.Info.Layout); Equal("GT", f.Info.Car);
    Equal(7, f.Completed); Equal(12345, f.CurrentMs); Equal(.25, f.Progress);
    Equal(18.0, f.Location?.X); Is(f.LapValid == null, "no invented validity");
});

Run("Challenge identity never admits names by substring", () =>
{
    var info = Kunos.Decode(Evo()).Info;
    foreach (var wrong in new[] { info with { Track = "Nordschleife" }, info with { Layout = "24h" },
        info with { Layout = "Sprint" }, info with { TrackLengthM = 20832 }, info with { Game = Wire.Ac },
        info with { Car = "ks_porsche_992_gt3_cup" }, info with { Car = "911 GT3 RS" },
        info with { Layout = null }, info with { OpenRoute = true } })
        Is(!ChallengeRules.Eligible(wrong), "false match");
});

Run("Monotonic sampling ceiling and no catch-up", () =>
{
    Throws<ArgumentOutOfRangeException>(() => new SamplingClock(61));
    using var t = new SamplingClock();
    var start = Stopwatch.GetTimestamp();
    for (int i = 0; i < 61; i++) Is(t.Next(default), "clock cancelled");
    double seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
    Is(seconds >= 1, "more than 60 intervals per second");
    Console.WriteLine($"  {60 / seconds:0.00} Hz scheduled, synthetic clock only");
    Thread.Sleep(35);
    t.Next(default);
    var after = t.NowUs;
    t.Next(default);
    Is(t.NowUs - after >= 16000, "catch-up burst");
});

LapChecks.All();
StorageChecks.All();
InputChecks.All();
ServerChecks.All();
LauncherChecks.All();
if (OperatingSystem.IsWindows()) Run("Windows read-only mappings and independent page cadence", TestPages);
Console.WriteLine($"{Passed} checks passed.");

[SupportedOSPlatform("windows")]
static void TestPages()
{
    if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
    string prefix = @"Local\NagiSynthetic_" + Guid.NewGuid().ToString("N") + "_";
    var source = new SharedPages(Wire.Evo, prefix);
    Equal(Probe.Missing, source.Poll(0, 0, out _));
    var r = Evo();
    using (var p = MemoryMappedFile.CreateNew(prefix + "physics", r.Physics.Length))
    using (var g = MemoryMappedFile.CreateNew(prefix + "graphics", r.Graphics.Length))
    using (var s = MemoryMappedFile.CreateNew(prefix + "static", r.Static.Length))
    {
        using var pv = p.CreateViewAccessor();
        using var gv = g.CreateViewAccessor();
        using var sv = s.CreateViewAccessor();
        pv.WriteArray(0, r.Physics, 0, r.Physics.Length);
        gv.WriteArray(0, r.Graphics, 0, r.Graphics.Length);
        sv.WriteArray(0, r.Static, 0, r.Static.Length);
        Equal(Probe.New, source.Poll(10, 10, out var raw));
        Equal(7450, Kunos.Decode(raw!).Rpm);
        Equal(Probe.Duplicate, source.Poll(20, 20, out _));
        pv.Write(0, 77); Equal(Probe.New, source.Poll(30, 30, out _));
        Equal(2L, source.PhysicsUpdates); Equal(1L, source.GraphicsUpdates);
        gv.Write(188, 77777); Equal(Probe.New, source.Poll(40, 40, out var last));
        Equal(77777, Kunos.Decode(last!).CurrentMs);
        Equal(2L, source.GraphicsUpdates);
    }
    Equal(Probe.Missing, source.Poll(50, 50, out _));
}
