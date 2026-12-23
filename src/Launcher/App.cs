using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace Nagi.Launcher;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--write-ico")
        {
            IconFactory.WriteIcoFile(args[1]);
            return 0;
        }

        if (args.Length >= 2 && args[0] == "--dashboard-screenshot")
        {
            int port = args.Length >= 3 && int.TryParse(args[2], out int p) ? p : 5279;
            var shotApp = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            var dash = new NativeDashboardWindow(port)
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -32000,
                Top = -32000
            };
            dash.Loaded += (_, _) =>
            {
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2800) };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    dash.CaptureWindowPng(args[1]);
                    dash.Close();
                };
                timer.Start();
            };
            shotApp.Run(dash);
            return 0;
        }

        if (args.Length >= 1 && args[0] == "--dashboard")
        {
            int port = args.Length >= 2 && int.TryParse(args[1], out int p) ? p : 5279;
            string root = ConfigStore.FindRepoRoot();
            var prefs = ConfigStore.LoadPrefs(root);
            var dashApp = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            dashApp.Run(new NativeDashboardWindow(port, initialPrefs: prefs, updatePrefs: fn =>
            {
                prefs = fn(prefs);
                try { ConfigStore.SavePrefs(root, prefs); } catch { }
            }));
            return 0;
        }

        string? screenshotPath = args.Length == 2 && args[0] == "--screenshot" ? args[1] : null;
        Mutex? single = null;
        if (screenshotPath == null)
        {
            single = new Mutex(true, @"Local\NagiMotorsportLauncher", out bool created);
            if (!created)
            {
                FocusExistingWindow();
                return 0;
            }
        }

        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            var win = new MainWindow(ConfigStore.FindRepoRoot(), preview: screenshotPath != null);
            if (screenshotPath != null)
            {
                win.ShowActivated = false;
                win.ShowInTaskbar = false;
                win.WindowStartupLocation = WindowStartupLocation.Manual;
                win.Left = -32000;
                win.Top = -32000;
                win.Loaded += (_, _) =>
                {
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                    timer.Tick += (_, _) =>
                    {
                        timer.Stop();
                        win.CaptureWindowPng(screenshotPath);
                        win.Close();
                    };
                    timer.Start();
                };
            }
            app.Run(win);
            return 0;
        }
        finally
        {
            single?.Dispose();
        }
    }

    private static void FocusExistingWindow()
    {
        var hwnd = FindWindowW(null, "Nagi Motorsport · 统一启动控制台");
        if (hwnd == IntPtr.Zero) return;
        ShowWindow(hwnd, 9); // SW_RESTORE
        SetForegroundWindow(hwnd);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowW(string? lpClassName, string lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
