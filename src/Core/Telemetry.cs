using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nagi.Core;

public static class Wire
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = 24
    };

    public const string Evo = "ACEVO";
    public const string Ac = "AC";
    public const string Bridge = "SimHub";
    public const string Demo = "Demo";
    public const string Udp = "DiRT";
    public const int MaxHz = 60;
}

public enum CaptureMode { Practice, Demo, Replay }
public enum Phase { Waiting, Live, Paused, Replay, Stale, Disconnected, Unsupported, Error }
public enum Verdict { Valid, Invalid, Pending, Incomplete }
public enum ChallengeRule { ValidOnly, Completed }

/// <summary>A private L0 record. Never serialize this object to the dashboard or the overlay.</summary>
public sealed record Snapshot(
    long UtcMs, long MonoUs, string Source, byte[] Physics, byte[] Graphics, byte[] Static,
    byte[]? Auxiliary = null, bool StalePages = false);

public sealed record SessionInfo(
    string Game, string? Version, string? Protocol, string? Car, string? Track,
    string? Layout, string? SessionType, string? SessionKey, double? TrackLengthM, bool OpenRoute = false)
{
    [JsonIgnore] public string TrackKey => JsonSerializer.Serialize(new[] { Game, Track, Layout });
    [JsonIgnore] public string ReferenceKey => JsonSerializer.Serialize(new[] { Game, Car, Track, Layout });
    [JsonIgnore] public bool Identified => !string.IsNullOrWhiteSpace(Car) && !string.IsNullOrWhiteSpace(Track);
    public string? CarClass => ChallengeRules.IsGt3(Car) ? "GT3" : null;
}

public readonly record struct Position(double X, double Y, double Z, string Origin);

/// <summary>Normalized values use SI units except km/h, rpm, litres, psi, g, degrees and milliseconds.
/// Null indicates no supported observation. Wheel order is FL, FR, RL, RR.</summary>
public sealed record Sample(SessionInfo Info, Phase Phase)
{
    public int? PhysicsId { get; init; }
    public int? GraphicsId { get; init; }
    public double? Speed { get; init; }
    public int? Rpm { get; init; }
    public int? MaxRpm { get; init; }
    public int? Gear { get; init; }
    public double? Throttle { get; init; }
    public double? Brake { get; init; }
    public double? Clutch { get; init; }
    public double? Handbrake { get; init; }
    public double? Steer { get; init; }
    public double? SteeringInput { get; init; }
    public double? Fuel { get; init; }
    public double? FuelPerLap { get; init; }
    public double? FuelLaps { get; init; }
    public double? FuelCapacity { get; init; }
    public double? FuelPressure { get; init; }
    public double? BatteryVoltage { get; init; }
    public double? Coolant { get; init; }
    public double? Air { get; init; }
    public double? Road { get; init; }
    public double? Wetness { get; init; }
    public string? Weather { get; init; }
    public double? Progress { get; init; }
    public Position? Location { get; init; }
    public double?[]? Velocity { get; init; }
    public double?[]? LocalVelocity { get; init; }
    public double?[]? AngularVelocity { get; init; }
    public double?[]? AccelerationG { get; init; }
    public double?[]? AttitudeRad { get; init; }
    public double?[]? WheelSpeed { get; init; }
    public double?[]? WheelLoad { get; init; }
    public double?[]? WheelSlip { get; init; }
    public double?[]? SlipRatio { get; init; }
    public double?[]? SlipAngleRad { get; init; }
    public double?[]? Suspension { get; init; }
    public double?[]? CamberRad { get; init; }
    public double?[]? TyreCore { get; init; }
    public double?[]? TyreSurface { get; init; }
    public double?[]? TyreInside { get; init; }
    public double?[]? TyreMiddle { get; init; }
    public double?[]? TyreOutside { get; init; }
    public double?[]? Pressure { get; init; }
    public double?[]? Wear { get; init; }
    public double?[]? BrakeTemp { get; init; }
    public double?[]? Damage { get; init; }
    public double?[]? SuspensionDamage { get; init; }
    public double?[]? RideHeight { get; init; }
    public double?[]? BrakeTorque { get; init; }
    public double?[]? PadLife { get; init; }
    public double?[]? DiscLife { get; init; }
    public double? TurboBar { get; init; }
    public double? Drs { get; init; }
    public double? ForceFeedback { get; init; }
    public double? BrakeBias { get; init; }
    public int? EngineMap { get; init; }
    public int? EngineBrake { get; init; }
    public int? Tc { get; init; }
    public int? Abs { get; init; }
    public bool? TcActive { get; init; }
    public bool? AbsActive { get; init; }
    public int? TyresOut { get; init; }
    public int? Completed { get; init; }
    public int? CurrentMs { get; init; }
    public int? LastMs { get; init; }
    public int? BestMs { get; init; }
    public int? DeltaMs { get; init; }
    public int? PredictedMs { get; init; }
    public int? IdealMs { get; init; }
    public int? Sector { get; init; }
    public int?[]? SplitsMs { get; init; }
    public bool? LapValid { get; init; }
    public bool? InPit { get; init; }
    public bool? InPitBox { get; init; }
    public bool? PitLimiter { get; init; }
    public bool? PlayerControlled { get; init; }
    public int? Flag { get; init; }
    public double? Fps { get; init; }
    public string? Supplement { get; init; }
}

public sealed record Reading(Snapshot Raw, Sample Data);
