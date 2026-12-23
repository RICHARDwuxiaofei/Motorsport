using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nagi.Launcher;

/// <summary>Keep missing, invalid and externally edited settings distinct. Never save a fallback.</summary>
internal sealed class ConfigDocument(string root)
{
    private static readonly JsonSerializerOptions Strict = new(ConfigStore.Json)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };
    private readonly string path = ConfigStore.ConfigPath(root);
    private readonly string backup = Path.Combine(root, ".local", "config.previous.json");
    private string? original;
    private bool loaded;

    public ServerConfig Value { get; private set; } = new();
    public string? Error { get; private set; }
    public bool CanRestore => loaded && File.Exists(backup);

    public void Reload()
    {
        loaded = false;
        try
        {
            original = ReadCurrent();
            loaded = true;
            Value = original == null ? new ServerConfig() : Parse(original);
            Error = null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or UnauthorizedAccessException or IOException)
        {
            Error = "无法读取或验证 config/config.json。原文件已保留，请修复后重新载入，或恢复上次备份。";
        }
    }

    private string? ReadCurrent()
    {
        try { return File.ReadAllText(path); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    private ServerConfig Parse(string text)
    {
        var cfg = JsonSerializer.Deserialize<ServerConfig>(text, Strict);
        if (cfg?.Viewer == null || ConfigStore.Validate(cfg, LaunchMode.Practice, null, root) != null)
            throw new InvalidDataException("配置文件的字段不完整或超出范围。");
        return cfg;
    }

    private void EnsureUnchanged()
    {
        if (!loaded || ReadCurrent() != original)
        {
            Error = "配置已被其他程序修改，请先重新载入。当前文件没有被覆盖。";
            throw new InvalidOperationException(Error);
        }
    }

    public void Save(ServerConfig next)
    {
        if (Error != null) throw new InvalidOperationException(Error);
        EnsureUnchanged();
        if (next == Value && original != null) return;
        var text = JsonSerializer.Serialize(next, Strict) + Environment.NewLine;
        Write(text, Parse(text), backup);
    }

    public void Restore()
    {
        if (!CanRestore) throw new InvalidOperationException("没有可用的配置备份。");
        var text = File.ReadAllText(backup);
        // Keep even a corrupt original for manual recovery, without replacing the known-good backup.
        var recovery = Path.Combine(root, ".local", $"config.replaced-{Guid.NewGuid():N}.json");
        Write(text, Parse(text), recovery);
    }

    private void Write(string text, ServerConfig config, string previousPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Directory.CreateDirectory(Path.GetDirectoryName(previousPath)!);
        var tmp = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tmp, text);
            EnsureUnchanged();
            if (original == null) File.Move(tmp, path);
            else File.Replace(tmp, path, previousPath);
            original = text;
            Value = config;
            Error = null;
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}
