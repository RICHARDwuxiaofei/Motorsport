using System.Buffers.Binary;
using Nagi.Core;

namespace Nagi.GameAdapters;

/// <summary>A fictional closed circuit with deterministic timing. Never part of any live adapter.</summary>
public static class Demo
{
    public static readonly SessionInfo Circuit = new("Nagi Simulator", "1", "Synthetic/1", "Nagi GT3",
        "Hoshino Circuit", "Grand Prix", "Practice", null, 4930);
    public const long SeedMs = 228572;
    public const long CycleMs = 463741;
    private static readonly int[] Times = [114628, 113944, 115808, 113361];
    private static readonly (double X, double Z)[] Knots =
    [
        (500, 401), (742, 334), (796, 310), (807, 282), (787, 254), (729, 252), (680, 220),
        (663, 171), (702, 123), (680, 80), (624, 53), (548, 65), (502, 150), (464, 177),
        (422, 171), (377, 121), (334, 115), (282, 145), (211, 246), (184, 252),
        (128, 219), (91, 232), (52, 309), (75, 356), (144, 367), (192, 346),
        (224, 303), (294, 300), (340, 329), (312, 408), (348, 447)
    ];
    private static readonly (double X, double Z, double D)[] Path = MakePath();
    private static (double, double, double)[] MakePath()
    {
        var pts = new List<(double X, double Z, double D)>();
        int n = Knots.Length;
        for (int i = 0; i < n; i++)
        {
            var a = Knots[(i + n - 1) % n]; var b = Knots[i];
            var c = Knots[(i + 1) % n]; var d = Knots[(i + 2) % n];
            for (int j = 0; j < 80; j++)
            {
                double t = j / 80d;
                double Curve(double u, double v, double w, double z) => v + .5 * t *
                    (w - u + t * (2 * u - 5 * v + 4 * w - z + t * (-u + 3 * v - 3 * w + z)));
                double x = Curve(a.X, b.X, c.X, d.X), y = Curve(a.Z, b.Z, c.Z, d.Z);
                double distance = pts.Count == 0 ? 0 : pts[^1].D +
                    Math.Sqrt(Math.Pow(x - pts[^1].X, 2) + Math.Pow(y - pts[^1].Z, 2));
                pts.Add((x, y, distance));
            }
        }
        var end = pts[^1];
        pts.Add((pts[0].X, pts[0].Z, end.D + Math.Sqrt(Math.Pow(pts[0].X-end.X,2)+Math.Pow(pts[0].Z-end.Z,2))));
        return pts.ToArray();
    }

    private static Position Locate(double fraction)
    {
        double at = fraction * Path[^1].D;
        int lo = 0, hi = Path.Length - 1;
        while (lo + 1 < hi)
        {
            int m = (lo + hi) / 2;
            if (Path[m].D < at) lo = m;
            else hi = m;
        }
        var a = Path[lo]; var b = Path[hi];
        double t = (at - a.D) / (b.D - a.D), scale = 4930 / Path[^1].D;
        return new((a.X + (b.X - a.X) * t) * scale, 0, (a.Z + (b.Z - a.Z) * t) * scale, "Synthetic");
    }

    public static Snapshot Raw(long utc, long mono, long elapsedMs)
    {
        byte[] b = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(b, elapsedMs);
        return new(utc, mono, Wire.Demo, b, [], []);
    }

    public static Sample At(long elapsedMs)
    {
        if (elapsedMs < 0) throw new InvalidDataException("Invalid demo position");
        long cycle = elapsedMs % CycleMs;
        int lap = 0;
        long ms = cycle;
        while (lap < Times.Length && ms >= Times[lap]) ms -= Times[lap++];
        if (lap == Times.Length) return new(Circuit, Phase.Disconnected);
        bool pit = lap == 3 && ms > 96000;
        double u = ms / (double)Times[lap], angle = u * Math.Tau;
        double Wave(int k, double shift = 0) => Math.Sin(k * angle + shift);
        double grip = Wave(9, 1.8) * .62 + Wave(4, .8) * .55 + Wave(17, .3) * .17;
        double speed = pit ? 56 : Math.Clamp(156 + grip * 75, 48, 282);
        double progress = u + (.62 * (Math.Cos(1.8) - Math.Cos(9 * angle + 1.8)) / 9
                                + .55 * (Math.Cos(.8) - Math.Cos(4 * angle + .8)) / 4
                                + .17 * (Math.Cos(.3) - Math.Cos(17 * angle + .3)) / 17) * 75 / (156 * Math.Tau);
        double slope = Wave(9, 3.37) + .43 * Wave(4, 2.37) + .37 * Wave(17, 1.87);
        int gear = Math.Clamp((int)(speed / 40) + 1, 1, 6);
        var gas = Math.Clamp(.56 + slope * .69, 0, 1);
        var brake = Math.Clamp(-slope - .35, 0, 1);
        double steer = Wave(8) * 42 + Wave(16, .4) * 24;
        var temp = 86 + Wave(4) * 3;
        int s1 = lap switch { 0 => 35706, 1 => 35082, _ => 34924 };
        int s2 = lap switch { 0 => 40123, 1 => 39918, _ => 40309 };
        return new(Circuit, Phase.Live)
        {
            Speed = speed, Gear = gear, Rpm = (int)(5220 + (speed - (gear - 1) * 40) * 51), MaxRpm = 8450,
            Throttle = gas, Brake = brake, Clutch = 0, Handbrake = 0,
            Steer = steer, SteeringInput = steer / 450, Progress = progress, Location = Locate(progress),
            AccelerationG = [steer / 38, 1 + Wave(22) * .1, slope * .8],
            Tc = 3, Abs = 4, TcActive = gas > .95 && steer > 35, AbsActive = brake > .82,
            BrakeBias = .548, EngineMap = 2, TyresOut = lap == 2 && ms is > 76000 and < 78000 ? 4 : 0,
            Fuel = 48.6 - cycle / 44000d, FuelPerLap = 2.6, FuelCapacity = 100,
            FuelLaps = (48.6 - cycle / 44000d) / 2.6, Coolant = 94 + Wave(3), Air = 22, Road = 31,
            Pressure = [26.7 + Wave(3) * .2, 26.9, 26.5, 26.8], TyreCore = [temp + 2, temp, temp - 3, temp - 2],
            BrakeTemp = [415 + brake * 170, 398 + brake * 170, 315 + brake * 130, 321 + brake * 130],
            Completed = lap, CurrentMs = (int)ms, LastMs = lap > 0 ? Times[lap - 1] : null,
            BestMs = lap > 0 ? Times[Math.Min(lap - 1, 1)] : null,
            DeltaMs = (int)(Wave(3, .1) * 308 + Wave(7) * 126 - 156), IdealMs = 113192,
            LapValid = !(lap == 2 && ms > 76000) && !pit,
            Sector = ms < s1 ? 1 : ms < s1 + s2 ? 2 : 3,
            SplitsMs = [ms >= s1 ? s1 : null, ms >= s1 + s2 ? s2 : null, null],
            PlayerControlled = true, InPit = pit, PitLimiter = pit, InPitBox = false,
            PhysicsId = (int)(cycle / 17), GraphicsId = (int)(cycle / 34), Fps = 144, Weather = "Clear"
        };
    }
}
