using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nagi.Launcher;

internal enum LaunchMode { Practice, Demo, Replay }

internal sealed record ViewerConfig(
    bool Enabled = false,
    string? BindAddress = null,
    string? ViewerAddress = null,
    int Port = 5280);

internal sealed record ServerConfig
{
    public string DataDirectory { get; init; } = "data";
    public int Port { get; init; } = 5279;
    public int SampleHz { get; init; } = 60;
    public bool SimHub { get; init; } = true;
    public string? DirtGame { get; init; }
    public int DirtPort { get; init; } = 20777;
    [JsonPropertyName("lan")]
    public ViewerConfig Viewer { get; init; } = new();
}

internal sealed record LauncherPrefs
{
    public string LastMode { get; init; } = "Practice";
    public string? LastReplayPath { get; init; }
    public bool AutoOpenDashboard { get; init; } = true;
    public bool StandaloneAppWindow { get; init; } = true;
    public bool KeepRunningOnClose { get; init; } = true;
}

internal sealed record TrackedServer(
    int Pid,
    int Port,
    string Mode,
    string? StartedUtc = null);

internal sealed record LiveSnapshot(
    bool Reachable,
    string? Mode,
    bool Ready,
    string? Phase,
    string? Source,
    bool Recording,
    double? PollHz,
    string? Track,
    string? Car,
    bool ChallengeArmed,
    int ChallengeCount,
    int ChallengeTarget,
    string? Error);

internal static class ConfigStore
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
        {
            if (File.Exists(Path.Combine(dir, "NagiMotorsport.slnx")))
                return dir;
            dir = Path.GetDirectoryName(dir);
        }
        if (File.Exists(Path.Combine(Environment.CurrentDirectory, "NagiMotorsport.slnx")))
            return Environment.CurrentDirectory;
        return Environment.CurrentDirectory;
    }

    public static string ConfigPath(string root) => Path.Combine(root, "config", "config.json");
    public static string PrefsPath(string root) => Path.Combine(root, ".local", "launcher-prefs.json");
    public static string StatePath(string root) => Path.Combine(root, ".local", "nagi-server.json");

    public static ServerConfig LoadConfig(string root)
    {
        var path = ConfigPath(root);
        if (!File.Exists(path)) return new ServerConfig();
        try
        {
            var cfg = JsonSerializer.Deserialize<ServerConfig>(File.ReadAllBytes(path), Json);
            return cfg ?? new ServerConfig();
        }
        catch
        {
            return new ServerConfig();
        }
    }

    public static void SaveConfig(string root, ServerConfig config)
    {
        var path = ConfigPath(root);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, Json) + Environment.NewLine);
        File.Move(tmp, path, true);
    }

    public static LauncherPrefs LoadPrefs(string root)
    {
        var path = PrefsPath(root);
        if (!File.Exists(path)) return new LauncherPrefs();
        try
        {
            return JsonSerializer.Deserialize<LauncherPrefs>(File.ReadAllBytes(path), Json) ?? new LauncherPrefs();
        }
        catch
        {
            return new LauncherPrefs();
        }
    }

    public static void SavePrefs(string root, LauncherPrefs prefs)
    {
        var path = PrefsPath(root);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(prefs, Json) + Environment.NewLine);
        File.Move(tmp, path, true);
    }

    public static TrackedServer? ReadTrackedServer(string root)
    {
        var path = StatePath(root);
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<TrackedServer>(File.ReadAllBytes(path), Json);
        }
        catch
        {
            return null;
        }
    }

    public static void WriteTrackedServer(string root, TrackedServer state)
    {
        var path = StatePath(root);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(state, Json) + Environment.NewLine);
    }

    public static void ClearTrackedServer(string root)
    {
        var path = StatePath(root);
        if (File.Exists(path))
        {
            try { File.Delete(path); } catch { }
        }
    }

    public static bool IsPrivateV4(string? text)
    {
        if (!IPAddress.TryParse(text, out var ip) || ip.ToString() != text) return false;
        return ip.GetAddressBytes() is [10, _, _, > 0 and < 255] or
            [172, >= 16 and <= 31, _, > 0 and < 255] or
            [192, 168, _, > 0 and < 255];
    }

    public static string? Validate(ServerConfig cfg, LaunchMode mode, string? replayPath, string root)
    {
        if (cfg.Port is < 1024 or > 65535)
            return "服务端口必须在 1024–65535 之间。";
        if (cfg.SampleHz is < 1 or > 60)
            return "采样率上限必须在 1–60 Hz 之间。";
        if (string.IsNullOrWhiteSpace(cfg.DataDirectory))
            return "数据存储目录不能为空。";
        if (cfg.DirtPort is < 1024 or > 65535)
            return "DiRT UDP 端口必须在 1024–65535 之间。";
        if (cfg.DirtGame is not (null or "DiRT 4" or "DiRT Rally" or "DiRT Rally 2.0"))
            return "无效的 DiRT 游戏协议选项。";
        if (cfg.Viewer.Enabled)
        {
            if (!IsPrivateV4(cfg.Viewer.BindAddress))
                return "启用局域网叠层时，本机绑定地址必须是有效的私网 IPv4。";
            if (!IsPrivateV4(cfg.Viewer.ViewerAddress))
                return "启用局域网叠层时，接收端地址必须是有效的私网 IPv4。";
            if (cfg.Viewer.BindAddress == cfg.Viewer.ViewerAddress)
                return "局域网绑定地址与接收端地址不能相同。";
            if (cfg.Viewer.Port is < 1024 or > 65535 || cfg.Viewer.Port == cfg.Port)
                return "局域网叠层端口必须在 1024–65535 之间且不能与主服务端口重复。";
        }
        if (mode == LaunchMode.Replay)
        {
            if (string.IsNullOrWhiteSpace(replayPath))
                return "录像回放模式需要选择 .nagi 原始遥测文件或会话目录。";
            var full = Path.IsPathRooted(replayPath) ? replayPath : Path.Combine(root, replayPath);
            if (!File.Exists(full) && !Directory.Exists(full))
                return "所选的回放文件或目录不存在。";
        }
        return null;
    }

    public static string? DetectPrivateIpv4()
    {
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                foreach (var addr in nic.GetIPProperties().UnicastAddresses)
                {
                    if (addr.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var text = addr.Address.ToString();
                    if (IsPrivateV4(text)) return text;
                }
            }
        }
        catch { }
        return null;
    }
}
