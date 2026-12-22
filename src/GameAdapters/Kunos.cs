using System.Globalization;
using Nagi.Core;

namespace Nagi.GameAdapters;

public static class Kunos
{
    // Known page prefix contracts. Extra bytes are kept verbatim for private reprocessing.
    public static Sample Decode(Snapshot raw)
    {
        Page p = new(raw.Physics), g = new(raw.Graphics), s = new(raw.Static);
        bool evo = raw.Source == Wire.Evo;
        if ((!evo && raw.Source != Wire.Ac) || p.Size < 32 || g.Size < 8)
            throw new InvalidDataException("Missing Kunos page prefix");
        Phase phase = g.Int(4) switch
        {
            0 => Phase.Waiting, 1 => Phase.Replay, 2 => Phase.Live, 3 => Phase.Paused, _ => Phase.Unsupported
        };
        var info = evo ? EvoIdentity(g, s) : AcIdentity(g, s);
        var speed = p.Float(28, 0, 800);
        var rpm = p.Int(20, 0, 50000);
        var gear = p.Int(16, 0, 16);
        if (phase == Phase.Live && (g.Size < (evo ? 3122 : 264) || p.Size < 416 ||
            speed == null && rpm == null && gear == null))
            phase = Phase.Unsupported;

        var sample = new Sample(info, phase)
        {
            PhysicsId = p.Int(0), GraphicsId = g.Int(0),
            Speed = speed, Rpm = rpm, Gear = gear - 1,
            Throttle = p.Float(4, 0, 1), Brake = p.Float(8, 0, 1),
            Fuel = p.Float(12, 0, 2000), Clutch = p.Float(364, 0, 1),
            Steer = p.Float(24, -40, 40) * (180 / Math.PI),
            Velocity = p.Floats(32, 3, -500, 500), AccelerationG = p.Floats(44, 3, -100, 100),
            WheelSlip = p.Floats(56), WheelLoad = p.Floats(72, allZeroMissing: true),
            Pressure = p.Floats(88, 4, 0, 200, true), WheelSpeed = p.Floats(104),
            Wear = p.Floats(120, 4, 0, 100, true), TyreCore = p.Floats(152, 4, -80, 500, true),
            CamberRad = p.Floats(168), Suspension = p.Floats(184),
            Drs = p.Float(200, 0, 1), AttitudeRad = p.Floats(208, 3, -50, 50),
            Damage = p.Floats(224, 5, 0), TyresOut = p.Int(244, 0, 4),
            PitLimiter = p.Flag(248), RideHeight = p.Floats(268, 2, allZeroMissing: true),
            TurboBar = p.Float(276, -5, 20), Air = p.Float(288, -90, 80), Road = p.Float(292, -90, 120),
            AngularVelocity = p.Floats(296, 3, -200, 200), ForceFeedback = p.Float(308, -10, 10),
            EngineBrake = p.Int(316, 0, 100), BrakeTemp = p.Floats(348, 4, -80, 2400, true),
            TyreInside = p.Floats(368, 4, -80, 500, true), TyreMiddle = p.Floats(384, 4, -80, 500, true),
            TyreOutside = p.Floats(400, 4, -80, 500, true), PlayerControlled = !p.Flag(416),
            BrakeBias = p.Float(564, 0.01, 1), LocalVelocity = p.Floats(568, 3, -500, 500)
        };
        if (!evo)
        {
            return sample with
            {
                MaxRpm = s.Int(412, 100, 50000), FuelCapacity = s.Float(416, 1, 2000),
                Completed = g.Int(132, 0, 100000), CurrentMs = g.Int(140, 0, 86400000),
                LastMs = g.Int(144, 1, 86400000), BestMs = g.Int(148, 1, 86400000),
                InPit = g.Flag(160), Sector = g.Int(164, 0, 20) + 1,
                Progress = g.Float(248, 0, 1), Location = g.Point(252, "AC"),
                Flag = g.Int(268, 0, 20), InPitBox = g.Flag(276),
                TcActive = p.Float(204, 0, 1) is double tc ? tc > 0 : null,
                AbsActive = p.Float(252, 0, 1) is double abs ? abs > 0 : null
            };
        }

        // Compare the 128-bit handles *in place*. Never send driver names or IDs to UI or analytics.
        bool? own = g.HasId(8) && g.HasId(24) ? g.EqualIds(8, 24) : null;
        var invalid = g.Bool(2849);
        var valid = g.Bool(3121);
        var current = g.Int(188, 0, 86400000);
        var best = g.Int(2400, 1, 86400000);
        var predicted = g.Int(192, 1, 86400000);
        var timed = current is > 0;
        var hp = g.Float(84, 0, 1);
        var gGear = g.Short(68, 0, 16);
        var resolvedGear = (phase == Phase.Paused || gear == 0) && gGear is > 0 ? gGear : gear ?? gGear;
        var resolvedSpeed = phase == Phase.Paused && speed is null or 0 ? g.Short(58, 0, 800) ?? speed : speed;
        var resolvedRpm = phase == Phase.Paused && rpm is null or 0 ? g.UShort(40, 0, 50000) ?? rpm : rpm;
        var tcFlag = p.Flag(672);
        var tcFloat = p.Float(204, 0, 1);
        var tcHud = g.Bool(45);
        bool? tcActive = tcFlag == true || tcFloat > 0 || tcHud == true ? true
            : tcFlag == false || tcFloat == 0 || tcHud == false ? false : null;
        var absFlag = p.Flag(676);
        var absFloat = p.Float(252, 0, 1);
        var absHud = g.Bool(46);
        bool? absActive = absFlag == true || absFloat > 0 || absHud == true ? true
            : absFlag == false || absFloat == 0 || absHud == false ? false : null;
        var physSteer = p.Float(24, -40, 40);
        var steerDeg = g.Int(156, -1800, 1800);
        double? steer = steerDeg is not null and not 0 ? steerDeg
            : steerDeg == 0 && (physSteer == null || Math.Abs(physSteer.Value) < 0.01) ? 0
            : sample.Steer;
        double? steerInput = g.Float(92, -1, 1) ?? (physSteer is >= -1.01 and <= 1.01 ? physSteer : null);
        double?[]? EvoTyres(int fieldOffset, double min, double max)
        {
            if (g.Size < 1244) return null;
            var a = new double?[4];
            for (int i = 0; i < 4; i++) a[i] = g.Float(220 + i * 256 + fieldOffset, min, max);
            return a.All(v => v is null or 0) ? null : a;
        }
        return sample with
        {
            Speed = resolvedSpeed, Rpm = resolvedRpm, Gear = resolvedGear - 1,
            PlayerControlled = own == false || sample.PlayerControlled == false ? false :
                own == true && sample.PlayerControlled == true ? true : null,
            Handbrake = hp, Steer = steer, SteeringInput = steerInput,
            Pressure = sample.Pressure ?? EvoTyres(8, 0, 200),
            TyreCore = sample.TyreCore ?? EvoTyres(12, -80, 500),
            BrakeTemp = sample.BrakeTemp ?? EvoTyres(16, -80, 2400),
            TyreInside = sample.TyreInside ?? EvoTyres(24, -80, 500),
            TyreMiddle = sample.TyreMiddle ?? EvoTyres(28, -80, 500),
            TyreOutside = sample.TyreOutside ?? EvoTyres(32, -80, 500),
            MaxRpm = p.Int(588, 100, 50000), SlipRatio = p.Floats(640), SlipAngleRad = p.Floats(656),
            TcActive = tcActive, AbsActive = absActive,
            SuspensionDamage = p.Floats(680), TyreSurface = p.Floats(696, 4, -80, 500, true),
            Coolant = p.Float(712, 1, 300) ?? g.Byte(116, 200),
            FuelPressure = g.Float(112, 0.01, 1000), BatteryVoltage = g.Float(1472, 0.01, 2000),
            BrakeTorque = p.Floats(716),
            PadLife = p.Floats(740, allZeroMissing: true), DiscLife = p.Floats(756, allZeroMissing: true),
            Fuel = sample.Fuel is > 0 ? sample.Fuel : g.Float(196, 0, 2000) ?? sample.Fuel,
            Progress = g.Float(1244, 0, 1), Location = VehiclePosition(p, g, own),
            FuelPerLap = g.Float(1460, 0.001, 1000), FuelLaps = g.Float(1464, 0.001, 10000),
            FuelCapacity = g.Float(3928, 1, 2000),
            Tc = g.Byte(1872, 100), Abs = g.Byte(1874, 100), EngineMap = g.Byte(1884, 100),
            BrakeBias = g.Float(1880, 0.01, 1) ?? sample.BrakeBias,
            Completed = g.Int(2384, 0, 100000), CurrentMs = current, LastMs = g.Int(2396, 1, 86400000),
            BestMs = best, PredictedMs = predicted,
            DeltaMs = timed && (best != null || predicted != null || g.Int(184) != 0)
                ? g.Int(184, -3600000, 3600000) : null,
            IdealMs = ParseTime(g.Text(2819, 15)), Flag = g.Int(2404, 0, 100),
            InPitBox = g.Bool(3119), InPit = g.Bool(3120), Fps = g.Int(3012, 1, 2000),
            LapValid = !timed ? null : invalid == true ? false : valid
        };
    }

    private static SessionInfo EvoIdentity(Page g, Page s)
    {
        var track = s.Text(136, 33);
        var layout = s.Text(169, 33);
        var protocol = s.Text(0, 15);
        var sessionType = s.Text(36, 33) ?? g.Text(2476, 33) ?? s.Int(32) switch
        {
            0 => "Time Attack", 1 => "Race", 2 => "Hot Stint", 3 => "Cruise", _ => null
        };
        var length = s.Float(204, 100, 200000) ?? (g.Float(2560, 0.1, 200) is double km ? km * 1000 : null);
        return new(Wire.Evo, s.Text(15, 15), protocol, g.Text(3086, 33), track, layout,
            sessionType, $"{s.Int(32)}/{s.Byte(69)}/{s.Byte(70)}", length,
            track?.Contains("freeroam", StringComparison.OrdinalIgnoreCase) == true ||
            layout?.Contains("freeroam", StringComparison.OrdinalIgnoreCase) == true);
    }

    private static SessionInfo AcIdentity(Page g, Page s) => new(Wire.Ac, s.Text(30, 30, true),
        s.Text(0, 30, true), s.Text(68, 66, true), s.Text(134, 66, true), s.Text(524, 66, true),
        g.Int(8) switch { 0 => "Practice", 1 => "Qualify", 2 => "Race", 3 => "Hotlap",
            4 => "Time Attack", 5 => "Drift", 6 => "Drag", _ => null }, null, s.Float(520, 100, 200000));

    private static Position? VehiclePosition(Page p, Page g, bool? own)
    {
        // A player's index is not necessarily zero. An unmatched slot is never used.
        if (g.Size >= 4900 && g.HasId(24))
            for (var i = 0; i < 60; ++i)
                if (g.EqualIds(24, 3940 + i * 16) && g.Point(3124 + i * 12, "Player") is { } player)
                    return player;
        if (own == false) return null;
        // Geometry fallback requires four plausible tyre contact points in world space.
        if (p.Point(420, "") is not { } fl || p.Point(432, "") is not { } fr ||
            p.Point(444, "") is not { } rl || p.Point(456, "") is not { } rr) return null;
        static double Length(Position a, Position b) => Math.Sqrt(
            Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));
        if (Length(fl, fr) is < 0.6 or > 3.5 || Length(rl, rr) is < 0.6 or > 3.5 ||
            Length(fl, rl) is < 1 or > 6 || Length(fr, rr) is < 1 or > 6) return null;
        return new((fl.X + fr.X + rl.X + rr.X) / 4, (fl.Y + fr.Y + rl.Y + rr.Y) / 4,
            (fl.Z + fr.Z + rl.Z + rr.Z) / 4, "Contacts");
    }

    private static int? ParseTime(string? text)
    {
        if (text == null) return null;
        if (TimeSpan.TryParseExact(text, [@"m\:ss\.fff", @"mm\:ss\.fff", @"h\:mm\:ss\.fff"],
            CultureInfo.InvariantCulture, out var t) && t.TotalMilliseconds is > 0 and < 86400000)
            return (int)t.TotalMilliseconds;
        return null;
    }
}
