using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace Nagi.Launcher;

internal sealed class ProcessControl : IDisposable
{
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromMilliseconds(1200) };
    public string Root { get; }

    public ProcessControl(string root) => Root = root;

    public static bool IsProcessAlive(int pid)
    {
        if (pid <= 0) return false;
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch
        {
            return false;
        }
    }

    public async Task<LiveSnapshot> ProbeAsync(int port, CancellationToken ct = default)
    {
        try
        {
            using var resp = await http.GetAsync($"http://127.0.0.1:{port}/api/live", ct);
            if (!resp.IsSuccessStatusCode)
                return Offline();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var r = doc.RootElement;
            string? Str(JsonElement el, string name) =>
                el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
                    ? v.GetString() : null;
            bool Bool(JsonElement el, string name) =>
                el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
            double? Num(JsonElement el, string name) =>
                el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
                    ? v.GetDouble() : null;
            int Int(JsonElement el, string name, int fallback = 0) =>
                el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
                    ? v.GetInt32() : fallback;

            JsonElement info = r.TryGetProperty("info", out var inf) ? inf : default;
            JsonElement diag = r.TryGetProperty("diagnostics", out var dg) ? dg : default;
            JsonElement stats = r.TryGetProperty("stats", out var st) ? st : default;
            JsonElement ch = stats.ValueKind == JsonValueKind.Object && stats.TryGetProperty("challenge", out var c) ? c : default;

            return new LiveSnapshot(
                Reachable: true,
                Mode: Str(r, "mode"),
                Ready: Bool(r, "ready"),
                Phase: Str(r, "phase"),
                Source: Str(r, "source"),
                Recording: Bool(r, "recording"),
                PollHz: Num(diag, "pollHz"),
                Track: Str(info, "track"),
                Car: Str(info, "car"),
                ChallengeArmed: Bool(ch, "armed"),
                ChallengeCount: Int(ch, "count"),
                ChallengeTarget: Int(ch, "target", 1000),
                Error: Str(r, "error"));
        }
        catch
        {
            return Offline();
        }
    }

    private static LiveSnapshot Offline() =>
        new(false, null, false, null, null, false, null, null, null, false, 0, 1000, null);

    public async Task<(bool Ok, string Output)> StartServerAsync(
        LaunchMode mode, string? replayPath, Action<string> log, CancellationToken ct = default)
    {
        var args = new List<string> { "-NoBrowser" };
        if (mode == LaunchMode.Demo) args.Add("-Demo");
        else if (mode == LaunchMode.Replay && !string.IsNullOrWhiteSpace(replayPath))
        {
            args.Add("-Replay");
            args.Add(replayPath);
        }
        return await RunPowerShellScriptAsync("Start-NagiMotorsport.ps1", args, log, ct);
    }

    public async Task<(bool Ok, string Message)> StopServerAsync(
        int port, bool force, Action<string> log, CancellationToken ct = default)
    {
        var tracked = ConfigStore.ReadTrackedServer(Root);
        int targetPort = tracked?.Port > 0 ? tracked.Port : port;

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{targetPort}/api/control/stop");
            req.Headers.Add("X-Nagi-Request", "local");
            using var resp = await http.SendAsync(req, ct);
            if ((int)resp.StatusCode == 202)
                log($"已向端口 {targetPort} 发送优雅停止请求…");
        }
        catch
        {
            if (tracked == null || !IsProcessAlive(tracked.Pid))
            {
                ConfigStore.ClearTrackedServer(Root);
                return (true, "后台服务当前未运行。");
            }
        }

        if (tracked is { Pid: > 0 })
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline && IsProcessAlive(tracked.Pid))
                await Task.Delay(180, ct);

            if (IsProcessAlive(tracked.Pid))
            {
                if (!force)
                    return (false, $"服务进程 (PID {tracked.Pid}) 在 10 秒内未退出，可重试强制停止。");
                try
                {
                    using var proc = Process.GetProcessById(tracked.Pid);
                    proc.Kill(true);
                    log($"已强制结束服务进程 (PID {tracked.Pid})。");
                }
                catch (Exception ex)
                {
                    return (false, $"强制结束失败：{ex.Message}");
                }
            }
            ConfigStore.ClearTrackedServer(Root);
            return (true, $"服务已安全停止 (PID {tracked.Pid})。");
        }

        // Wait briefly for an untracked instance on the port to drop off.
        var waitUntil = DateTime.UtcNow.AddSeconds(6);
        while (DateTime.UtcNow < waitUntil)
        {
            var probe = await ProbeAsync(targetPort, ct);
            if (!probe.Reachable) break;
            await Task.Delay(200, ct);
        }
        return (true, $"端口 {targetPort} 上的服务已停止。");
    }

    public Task<(bool Ok, string Output)> BuildAsync(Action<string> log, CancellationToken ct = default) =>
        RunPowerShellScriptAsync("Build-NagiMotorsport.ps1", ["-SkipRestore", "-SkipTests", "-SkipLauncher"], log, ct);

    public Task<(bool Ok, string Output)> InstallSimHubBridgeAsync(bool buildOnly, Action<string> log, CancellationToken ct = default) =>
        RunPowerShellScriptAsync("Install-SimHubBridge.ps1", buildOnly ? ["-BuildOnly"] : [], log, ct);

    public Task<(bool Ok, string Output)> CreateDesktopShortcutAsync(Action<string> log, CancellationToken ct = default) =>
        RunPowerShellScriptAsync("Create-DesktopShortcut.ps1", [], log, ct);

    private async Task<(bool Ok, string Output)> RunPowerShellScriptAsync(
        string scriptName, IReadOnlyList<string> scriptArgs, Action<string> log, CancellationToken ct)
    {
        var scriptPath = Path.Combine(Root, scriptName);
        if (!File.Exists(scriptPath))
            return (false, $"找不到脚本：{scriptName}");

        var shell = ResolvePowerShell();
        var psi = new ProcessStartInfo
        {
            FileName = shell,
            WorkingDirectory = Root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-File");
        psi.ArgumentList.Add(scriptPath);
        foreach (var arg in scriptArgs)
            psi.ArgumentList.Add(arg);

        var sb = new StringBuilder();
        using var proc = new Process { StartInfo = psi };
        proc.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            sb.AppendLine(e.Data);
            log(e.Data);
        };
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            sb.AppendLine(e.Data);
            log("[ERR] " + e.Data);
        };

        try
        {
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            await proc.WaitForExitAsync(ct);
            return (proc.ExitCode == 0, sb.ToString().Trim());
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static string ResolvePowerShell()
    {
        string pwsh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe");
        if (File.Exists(pwsh)) return pwsh;
        return "powershell.exe";
    }

    public static void OpenUrl(string url, bool standaloneAppWindow)
    {
        if (standaloneAppWindow)
        {
            string? browser = FindChromiumBrowser();
            if (browser != null)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = browser,
                    Arguments = $"--app={url}",
                    UseShellExecute = false
                });
                return;
            }
        }
        Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
    }

    public static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{path}\"", UseShellExecute = true });
    }

    private static string? FindChromiumBrowser()
    {
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string[] candidates =
        [
            Path.Combine(pf86, "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(pf, "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(pf, "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(pf86, "Google", "Chrome", "Application", "chrome.exe")
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    public void Dispose() => http.Dispose();
}
