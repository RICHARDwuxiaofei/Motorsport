using System.Text;
using Nagi.Core;

namespace Nagi.GameAdapters;

/// <summary>Opt-in Codemasters extradata=3. The packet does not identify the game or the route.</summary>
public static class Dirt
{
    public static Sample Decode(Snapshot raw)
    {
        string game = Encoding.UTF8.GetString(raw.Static);
        if (game is not ("DiRT 4" or "DiRT Rally" or "DiRT Rally 2.0") || raw.Physics.Length != 264)
            throw new InvalidDataException("Expected the configured 264-byte DiRT format");
        Page p = new(raw.Physics);
        double? length = p.Float(244, 100, 200000);
        var progress = p.Float(8, 0, 200000) / length;
        var gear = p.Float(132, -1, 10);
        var info = new SessionInfo(game, null, "UDP/3", null, null, null, "Stage", null, length, true);
        static double?[]? Order(double?[]? a) => a == null ? null : [a[2], a[3], a[0], a[1]];
        return new(info, Phase.Live)
        {
            Speed = p.Float(28, 0, 220) * 3.6, Rpm = (int?)(p.Float(148, 0, 5000) * 10),
            MaxRpm = (int?)(p.Float(252, 1, 5000) * 10), Gear = gear == 10 ? -1 : (int?)gear,
            Throttle = p.Float(116, 0, 1), Brake = p.Float(124, 0, 1), Clutch = p.Float(128, 0, 1),
            SteeringInput = p.Float(120, -1, 1), Location = p.Point(16, "UDP"),
            Velocity = p.Floats(32, 3), Suspension = Order(p.Floats(68))?.Select(x => x / 1000).ToArray(),
            AccelerationG = [p.Float(136, -100, 100), null, p.Float(140, -100, 100)],
            BrakeTemp = Order(p.Floats(204, 4, -80, 2400, true)),
            LastMs = (int?)(p.Float(248, .001, 86400) * 1000),
            CurrentMs = (int?)(p.Float(4, 0, 86400) * 1000),
            Progress = progress is >= 0 and <= 1 ? progress : null
        };
    }
}
