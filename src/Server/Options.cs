using System.Net;
using System.Text.Json;
using Nagi.Core;

namespace Nagi.Server;

public sealed record ViewerNetwork(bool Enabled = false, string? BindAddress = null, string? ViewerAddress = null,
    int Port = 5280)
{
    public static bool PrivateV4(string? text)
    {
        if (!IPAddress.TryParse(text, out var ip) || ip.ToString() != text) return false;
        return ip.GetAddressBytes() is [10, _, _, > 0 and < 255] or
            [172, >= 16 and <= 31, _, > 0 and < 255] or [192, 168, _, > 0 and < 255];
    }
}

public sealed record Options
{
    public int Port { get; init; } = 5279;
    public int SampleHz { get; init; } = Wire.MaxHz;
    public string DataDirectory { get; init; } = "data";
    public bool SimHub { get; init; } = true;
    public string? DirtGame { get; init; }
    public int DirtPort { get; init; } = 20777;
    [System.Text.Json.Serialization.JsonPropertyName("lan")]
    public ViewerNetwork Viewer { get; init; } = new();
    [System.Text.Json.Serialization.JsonIgnore] public CaptureMode Mode { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public string? ReplayPath { get; init; }

    public static Options Parse(string[] args)
    {
        static string? Env(string key) => Environment.GetEnvironmentVariable(key);
        string? Value(string flag)
        {
            int i = Array.IndexOf(args, flag);
            if (i == -1) return null;
            if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Missing {flag} value");
            return args[i + 1];
        }
        var seen = new HashSet<string>();
        for (int i = 0; i < args.Length; i++)
        {
            var key = args[i];
            if (!seen.Add(key)) throw new ArgumentException("Duplicate option");
            if (key == "--demo") continue;
            if (key is not ("--config" or "--data" or "--port" or "--replay") ||
                string.IsNullOrWhiteSpace(Value(key))) throw new ArgumentException("Invalid option");
            i++;
        }
        var path = Value("--config") ?? "config/config.json";
        if (Value("--config") != null && !File.Exists(path)) throw new ArgumentException("Missing config");
        var cfg = File.Exists(path) ? JsonSerializer.Deserialize<Options>(File.ReadAllBytes(path), Wire.Json)
                  ?? throw new InvalidDataException("Missing configuration") : new Options();
        var replay = Value("--replay");
        if (replay != null && args.Contains("--demo")) throw new ArgumentException("Conflicting modes");
        cfg = cfg with
        {
            DataDirectory = Path.GetFullPath(Value("--data") ?? Env("NAGI_DATA_DIR") ?? cfg.DataDirectory),
            Port = (Value("--port") ?? Env("NAGI_PORT")) is { } p ? int.Parse(p) : cfg.Port,
            SampleHz = Env("NAGI_SAMPLE_HZ") is { } hz ? int.Parse(hz) : cfg.SampleHz,
            Mode = replay != null ? CaptureMode.Replay : args.Contains("--demo") ? CaptureMode.Demo : CaptureMode.Practice,
            ReplayPath = replay == null ? null : Path.GetFullPath(replay)
        };
        var www = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        string relative = Path.GetRelativePath(www, cfg.DataDirectory);
        if (relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !Path.IsPathRooted(relative))
            throw new ArgumentException("Runtime files cannot be in the web root");
        if (cfg.Port is < 1024 or > 65535 || cfg.SampleHz is < 1 or > Wire.MaxHz ||
            cfg.DirtPort is < 1024 or > 65535 || cfg.DirtGame is not (null or "DiRT 4" or "DiRT Rally" or "DiRT Rally 2.0"))
            throw new ArgumentException("Invalid listener or sampling values");
        if (cfg.Viewer == null || cfg.Viewer.Enabled && (!ViewerNetwork.PrivateV4(cfg.Viewer.BindAddress) ||
            !ViewerNetwork.PrivateV4(cfg.Viewer.ViewerAddress) || cfg.Viewer.BindAddress == cfg.Viewer.ViewerAddress ||
            cfg.Viewer.Port is < 1024 or > 65535 || cfg.Viewer.Port == cfg.Port))
            throw new ArgumentException("LAN requires two distinct private IPv4 addresses and a dedicated port");
        if (cfg.ReplayPath != null && !File.Exists(cfg.ReplayPath) && !Directory.Exists(cfg.ReplayPath))
            throw new ArgumentException("Missing replay file or directory");
        return cfg;
    }
}
