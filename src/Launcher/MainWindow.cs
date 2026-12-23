using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace Nagi.Launcher;

internal sealed class MainWindow : Window
{
    private readonly string root;
    private readonly ProcessControl ctl;
    private readonly DispatcherTimer pollTimer;

    private readonly ConfigDocument document;
    private readonly bool preview;
    private ServerConfig savedConfig;
    private bool restartPending;
    private LauncherPrefs prefs;
    private LaunchMode selectedMode = LaunchMode.Practice;
    private string? selectedDirtGame;
    private LiveSnapshot? latestLive;
    private TrackedServer? latestTracked;
    private bool busy;
    private bool dirtyConfig;
    private string? lastLogState;

    // Header status widgets
    private readonly Border statusBadge;
    private readonly Ellipse statusDot;
    private readonly TextBlock statusText;
    private readonly TextBlock liveMetaText;
    private readonly TextBlock bannerText;
    private readonly Border bannerBox;

    // Mode cards
    private readonly Dictionary<LaunchMode, Border> modeCards = [];
    private readonly StackPanel replayRow;
    private readonly TextBox replayPathBox;

    // Action buttons & launch options
    private readonly Button primaryBtn;
    private readonly Button restartBtn;
    private readonly Button stopBtn;
    private readonly CheckBox autoOpenCheck;
    private readonly CheckBox preferNativeCheck;
    private readonly CheckBox appWindowCheck;
    private readonly CheckBox keepRunningCheck;
    private readonly List<Button> quickRouteButtons = [];
    private readonly Button copyObsBtn;
    private NativeDashboardWindow? nativeDashboard;

    // Config inputs
    private readonly TextBox portBox;
    private readonly TextBox hzBox;
    private readonly TextBox dataDirBox;
    private readonly CheckBox simHubCheck;
    private readonly Dictionary<string, Button> dirtButtons = [];
    private readonly TextBox dirtPortBox;
    private readonly CheckBox lanCheck;
    private readonly Grid lanFieldsGrid;
    private readonly TextBox lanBindBox;
    private readonly TextBox lanViewerBox;
    private readonly TextBox lanPortBox;
    private readonly Button saveCfgBtn;
    private readonly Button resetCfgBtn;
    private readonly Button buildBtn;
    private readonly Button simHubInstallBtn;
    private readonly Button shortcutBtn;

    // Log panel
    private readonly TextBox logBox;

    public MainWindow(string repoRoot, bool preview = false)
    {
        root = repoRoot;
        ctl = new ProcessControl(root);
        this.preview = preview;
        document = new ConfigDocument(root);
        if (!preview) document.Reload();
        savedConfig = document.Value;
        prefs = preview ? new LauncherPrefs() : ConfigStore.LoadPrefs(root);
        selectedMode = Enum.TryParse<LaunchMode>(prefs.LastMode, true, out var parsed) ? parsed : LaunchMode.Practice;
        selectedDirtGame = savedConfig.DirtGame;

        Title = "Nagi Motorsport · 统一启动控制台";
        Width = 1080;
        Height = 815;
        MinWidth = 960;
        MinHeight = 740;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Palette.Bg;
        Foreground = Palette.Ink;
        FontFamily = Palette.Sans;
        Icon = IconFactory.RenderLogo(64);
        Resources.MergedDictionaries.Add(Palette.BuildTheme());
        Palette.EnableDarkTitleBar(this);

        var shell = new Grid { Background = Palette.Bg };
        shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
        shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Banner
        shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Body
        shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(130) }); // Logs

        // ── Header ──
        var header = new Border
        {
            Background = Palette.TopBar,
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(20, 13, 20, 13)
        };
        var hGrid = new Grid();
        hGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var brandPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        brandPanel.Children.Add(new Image
        {
            Source = IconFactory.RenderLogo(48),
            Width = 34,
            Height = 34,
            Margin = new Thickness(0, 0, 11, 0)
        });
        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new TextBlock { FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
        titleRow.Inlines.Add(new Run("NAGI ") { Foreground = Brushes.White });
        titleRow.Inlines.Add(new Run("MOTORSPORT") { Foreground = Palette.Mute, FontWeight = FontWeights.SemiBold });
        titleStack.Children.Add(titleRow);
        titleStack.Children.Add(new TextBlock
        {
            Text = "LOCAL TELEMETRY WORKSTATION · LAUNCHER v0.1.0",
            FontFamily = Palette.Mono,
            FontSize = 10.5,
            Foreground = Palette.Red
        });
        brandPanel.Children.Add(titleStack);
        hGrid.Children.Add(brandPanel);

        liveMetaText = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(16, 0, 14, 0),
            FontFamily = Palette.Mono,
            FontSize = 12,
            Foreground = Palette.Mute,
            TextWrapping = TextWrapping.Wrap,
            Text = "正在检测后台服务…"
        };
        Grid.SetColumn(liveMetaText, 1);
        hGrid.Children.Add(liveMetaText);

        statusDot = new Ellipse { Width = 8, Height = 8, Fill = Palette.Mute, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        statusText = new TextBlock { Text = "检测中", FontFamily = Palette.Mono, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Palette.Mute, VerticalAlignment = VerticalAlignment.Center };
        var badgeInner = new StackPanel { Orientation = Orientation.Horizontal };
        badgeInner.Children.Add(statusDot);
        badgeInner.Children.Add(statusText);
        statusBadge = new Border
        {
            Background = Palette.Raised,
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(10, 5, 10, 5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = badgeInner
        };
        Grid.SetColumn(statusBadge, 2);
        hGrid.Children.Add(statusBadge);
        header.Child = hGrid;
        shell.Children.Add(header);

        // ── Inline Notice Banner ──
        bannerText = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = Palette.Ink };
        bannerBox = new Border
        {
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(18, 12, 18, 0),
            Padding = new Thickness(12, 8, 12, 8),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Child = bannerText
        };
        Grid.SetRow(bannerBox, 1);
        shell.Children.Add(bannerBox);

        // ── Main Two-Column Content ──
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(18, 14, 18, 10)
        };
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.06, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

        // ── LEFT COLUMN: Mode Selection, Service Controls, Quick Links ──
        var left = new StackPanel();

        // 1) Mode Selection Card
        var modeBody = new StackPanel();
        modeBody.Children.Add(Palette.SectionTitle("运行模式", "三套数据目录完全隔离，测试绝不污染真实记录"));

        var modeGrid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 6) };
        modeGrid.Children.Add(BuildModeCard(LaunchMode.Practice, "真实练习 / 千圈挑战", "采集 EVO / AC / DiRT / SimHub\n默认普通练习，挑战需手动开启", new Thickness(0, 0, 6, 0)));
        modeGrid.Children.Add(BuildModeCard(LaunchMode.Demo, "DEMO 演示模式", "隔离的合成 GT3 回路\n适合调布局、配 OBS 与功能测试", new Thickness(3, 0, 3, 0)));
        modeGrid.Children.Add(BuildModeCard(LaunchMode.Replay, "L0 录像回放", "离线重播已录制的 .nagi 文件\n不写入真实练习数据", new Thickness(6, 0, 0, 0)));
        modeBody.Children.Add(modeGrid);

        replayRow = new StackPanel { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        replayRow.Children.Add(FieldLabel("回放文件或会话目录 (.nagi)"));
        var replayGrid = new Grid();
        replayGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        replayGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        replayGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        replayPathBox = new TextBox { Text = prefs.LastReplayPath ?? "" };
        replayPathBox.TextChanged += (_, _) =>
        {
            if (latestLive?.Mode == "Replay") restartPending = true;
            SavePrefsSilent();
            UpdateControlsState();
        };
        replayGrid.Children.Add(replayPathBox);
        var pickFileBtn = new Button { Content = "选文件", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 5, 10, 5) };
        pickFileBtn.Click += (_, _) => PickReplayFile();
        Grid.SetColumn(pickFileBtn, 1);
        replayGrid.Children.Add(pickFileBtn);
        var pickDirBtn = new Button { Content = "选目录", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 5, 10, 5) };
        pickDirBtn.Click += (_, _) => PickReplayFolder();
        Grid.SetColumn(pickDirBtn, 2);
        replayGrid.Children.Add(pickDirBtn);
        replayRow.Children.Add(replayGrid);
        modeBody.Children.Add(replayRow);
        left.Children.Add(Palette.CardBox(modeBody));

        // 2) Service Control Card
        var ctrlBody = new StackPanel();
        ctrlBody.Children.Add(Palette.SectionTitle("服务启停与启动行为"));

        var actionGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        primaryBtn = new Button { Content = "启动服务", Style = (Style)Resources["PrimaryButton"], Padding = new Thickness(14, 10, 14, 10), FontSize = 14 };
        primaryBtn.Click += async (_, _) => await PrimaryActionAsync();
        actionGrid.Children.Add(primaryBtn);

        restartBtn = new Button { Content = "重启服务", Padding = new Thickness(10, 10, 10, 10) };
        restartBtn.Click += async (_, _) => await RestartServerAsync();
        Grid.SetColumn(restartBtn, 2);
        actionGrid.Children.Add(restartBtn);

        stopBtn = new Button { Content = "停止服务", Style = (Style)Resources["DangerButton"], Padding = new Thickness(10, 10, 10, 10) };
        stopBtn.Click += async (_, _) => await StopServerActionAsync();
        Grid.SetColumn(stopBtn, 4);
        actionGrid.Children.Add(stopBtn);
        ctrlBody.Children.Add(actionGrid);

        autoOpenCheck = new CheckBox { Content = "启动服务后自动打开驾驶主屏", IsChecked = prefs.AutoOpenDashboard, Margin = new Thickness(0, 0, 0, 6) };
        preferNativeCheck = new CheckBox { Content = "优先使用原生 WPF 驾驶屏（零浏览器套壳，可绑核显 0 占独显显存）", IsChecked = prefs.PreferNativeDashboard, Margin = new Thickness(0, 0, 0, 6) };
        appWindowCheck = new CheckBox { Content = "网页管理/编辑器使用独立无边框窗口（Edge / Chrome --app）", IsChecked = prefs.StandaloneAppWindow, Margin = new Thickness(0, 0, 0, 6) };
        keepRunningCheck = new CheckBox { Content = "关闭此启动器窗口时，保持后台遥测服务继续运行", IsChecked = prefs.KeepRunningOnClose };
        autoOpenCheck.Click += (_, _) => SavePrefsSilent();
        preferNativeCheck.Click += (_, _) => SavePrefsSilent();
        appWindowCheck.Click += (_, _) => SavePrefsSilent();
        keepRunningCheck.Click += (_, _) => SavePrefsSilent();
        ctrlBody.Children.Add(autoOpenCheck);
        ctrlBody.Children.Add(preferNativeCheck);
        ctrlBody.Children.Add(appWindowCheck);
        ctrlBody.Children.Add(keepRunningCheck);
        left.Children.Add(Palette.CardBox(ctrlBody));

        // 3) Quick Navigation & OBS Card
        var navBody = new StackPanel();
        navBody.Children.Add(Palette.SectionTitle("工作站快捷入口与直播叠层", "原生屏记住副屏位置/全屏/单位 · 历史页含单圈对比与热力图"));

        var navGrid = new UniformGrid { Columns = 4 };
        AddQuickAction(navGrid, "原生驾驶屏", OpenNativeDashboard, true, "打开纯原生 WPF 副屏驾驶工作站（记住显示器坐标、全屏、刷新率与 KM/H·MPH，可绑核显零独显占用）");
        AddQuickButton(navGrid, "历史与对比", "/history", false, "查看历史场次、圈速趋势图、单圈参考对比 Δt 曲线与赛道热力图");
        AddQuickButton(navGrid, "千圈挑战", "/challenge", false);
        AddQuickButton(navGrid, "诊断面板", "/debug", false);
        AddQuickButton(navGrid, "驾驶布局编辑", "/editor", false);
        AddQuickButton(navGrid, "叠层布局编辑", "/overlay/editor", false);
        AddQuickButton(navGrid, "预览透明叠层", "/overlay", false);

        copyObsBtn = new Button { Content = "复制 OBS 地址", Margin = new Thickness(3), Padding = new Thickness(6, 8, 6, 8), FontSize = 12 };
        copyObsBtn.Click += (_, _) => CopyObsUrl();
        navGrid.Children.Add(copyObsBtn);

        navBody.Children.Add(navGrid);
        left.Children.Add(Palette.CardBox(navBody, new Thickness(0)));

        columns.Children.Add(left);

        // ── RIGHT COLUMN: Settings, Data Sources, LAN, Maintenance ──
        var right = new StackPanel();

        // 1) Core Settings & Data Sources Card
        var cfgBody = new StackPanel();
        cfgBody.Children.Add(Palette.SectionTitle("监听与数据源开关", "保存到本地 config/config.json（绝不提交公开仓库）"));

        var topFields = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        topFields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topFields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        topFields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topFields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        topFields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });

        var portStack = new StackPanel();
        portStack.Children.Add(FieldLabel("服务端口 (Port)"));
        portBox = new TextBox { Text = savedConfig.Port.ToString() };
        portBox.TextChanged += (_, _) => MarkDirty();
        portStack.Children.Add(portBox);
        topFields.Children.Add(portStack);

        var hzStack = new StackPanel();
        hzStack.Children.Add(FieldLabel("采样上限 (1–60 Hz)"));
        hzBox = new TextBox { Text = savedConfig.SampleHz.ToString() };
        hzBox.TextChanged += (_, _) => MarkDirty();
        hzStack.Children.Add(hzBox);
        Grid.SetColumn(hzStack, 2);
        topFields.Children.Add(hzStack);

        var dirStack = new StackPanel();
        dirStack.Children.Add(FieldLabel("数据目录"));
        var dirRow = new Grid();
        dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        dataDirBox = new TextBox { Text = savedConfig.DataDirectory };
        dataDirBox.TextChanged += (_, _) => MarkDirty();
        dirRow.Children.Add(dataDirBox);
        var openDataBtn = new Button { Content = "打开", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(9, 5, 9, 5), FontSize = 12 };
        openDataBtn.Click += (_, _) => OpenDataDirectory();
        Grid.SetColumn(openDataBtn, 1);
        dirRow.Children.Add(openDataBtn);
        dirStack.Children.Add(dirRow);
        Grid.SetColumn(dirStack, 4);
        topFields.Children.Add(dirStack);
        cfgBody.Children.Add(topFields);

        // SimHub Row
        var simHubRow = new Grid { Margin = new Thickness(0, 2, 0, 4) };
        simHubRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        simHubRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        simHubCheck = new CheckBox { Content = "启用 SimHub 辅助桥接", IsChecked = savedConfig.SimHub, Margin = new Thickness(0, 0, 8, 0) };
        simHubCheck.Click += (_, _) => MarkDirty();
        simHubRow.Children.Add(simHubCheck);
        simHubInstallBtn = new Button { Content = "安装 SimHub 插件", Padding = new Thickness(9, 4, 9, 4), FontSize = 11.5 };
        simHubInstallBtn.Click += async (_, _) => await InstallSimHubActionAsync();
        Grid.SetColumn(simHubInstallBtn, 1);
        simHubRow.Children.Add(simHubInstallBtn);
        cfgBody.Children.Add(simHubRow);
        cfgBody.Children.Add(new TextBlock
        {
            Text = "通过本机命名管道补充辅助字段，不替代 EVO / AC 直接共享内存。",
            FontSize = 11,
            Foreground = Palette.Mute,
            Margin = new Thickness(20, 0, 0, 10)
        });

        // DiRT UDP Row
        cfgBody.Children.Add(FieldLabel("DiRT UDP 协议（extradata=3）与端口"));
        var dirtRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        dirtRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        dirtRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        dirtRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });

        var dirtSeg = new UniformGrid { Columns = 4 };
        AddDirtButton(dirtSeg, "", "关闭");
        AddDirtButton(dirtSeg, "DiRT 4", "DiRT 4");
        AddDirtButton(dirtSeg, "DiRT Rally", "DiRT Rally");
        AddDirtButton(dirtSeg, "DiRT Rally 2.0", "DR 2.0");
        dirtRow.Children.Add(dirtSeg);

        dirtPortBox = new TextBox { Text = savedConfig.DirtPort.ToString(), ToolTip = "DiRT UDP 监听端口" };
        dirtPortBox.TextChanged += (_, _) => MarkDirty();
        Grid.SetColumn(dirtPortBox, 2);
        dirtRow.Children.Add(dirtPortBox);
        cfgBody.Children.Add(dirtRow);

        // LAN Overlay Section
        var lanHeader = new Grid { Margin = new Thickness(0, 2, 0, 4) };
        lanHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        lanHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        lanCheck = new CheckBox { Content = "启用局域网独立直播叠层（双机推流）", IsChecked = savedConfig.Viewer.Enabled, Margin = new Thickness(0, 0, 8, 0) };
        lanCheck.Click += (_, _) => { UpdateLanEnabled(); MarkDirty(); };
        lanHeader.Children.Add(lanCheck);
        var detectIpBtn = new Button { Content = "检测本机内网 IP", Padding = new Thickness(9, 4, 9, 4), FontSize = 11.5 };
        detectIpBtn.Click += (_, _) => DetectLocalIp();
        Grid.SetColumn(detectIpBtn, 1);
        lanHeader.Children.Add(detectIpBtn);
        cfgBody.Children.Add(lanHeader);
        cfgBody.Children.Add(new TextBlock
        {
            Text = "仅向指定私网接收端开放只读 /overlay，管理接口仍锁定本机 127.0.0.1。",
            FontSize = 11,
            Foreground = Palette.Mute,
            Margin = new Thickness(20, 0, 0, 8)
        });

        lanFieldsGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        lanFieldsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        lanFieldsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        lanFieldsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        lanFieldsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        lanFieldsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });

        var bindStack = new StackPanel();
        bindStack.Children.Add(FieldLabel("本机私网 IPv4"));
        lanBindBox = new TextBox { Text = savedConfig.Viewer.BindAddress ?? "", ToolTip = "本机内网 IPv4 地址" };
        lanBindBox.TextChanged += (_, _) => MarkDirty();
        bindStack.Children.Add(lanBindBox);
        lanFieldsGrid.Children.Add(bindStack);

        var viewerStack = new StackPanel();
        viewerStack.Children.Add(FieldLabel("接收机私网 IPv4"));
        lanViewerBox = new TextBox { Text = savedConfig.Viewer.ViewerAddress ?? "", ToolTip = "推流/副机内网 IPv4 地址" };
        lanViewerBox.TextChanged += (_, _) => MarkDirty();
        viewerStack.Children.Add(lanViewerBox);
        Grid.SetColumn(viewerStack, 2);
        lanFieldsGrid.Children.Add(viewerStack);

        var lanPortStack = new StackPanel();
        lanPortStack.Children.Add(FieldLabel("叠层端口"));
        lanPortBox = new TextBox { Text = savedConfig.Viewer.Port.ToString() };
        lanPortBox.TextChanged += (_, _) => MarkDirty();
        lanPortStack.Children.Add(lanPortBox);
        Grid.SetColumn(lanPortStack, 4);
        lanFieldsGrid.Children.Add(lanPortStack);
        cfgBody.Children.Add(lanFieldsGrid);

        // Save / Reset / Maintenance Buttons
        var cfgActions = new Grid();
        cfgActions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cfgActions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cfgActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cfgActions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cfgActions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        saveCfgBtn = new Button { Content = "保存配置", Padding = new Thickness(12, 7, 12, 7) };
        saveCfgBtn.Click += (_, _) =>
        {
            if (document.Error != null) LoadConfigAction(restore: false);
            else SaveConfigAction();
        };
        cfgActions.Children.Add(saveCfgBtn);

        resetCfgBtn = new Button { Content = "恢复默认", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 7, 10, 7) };
        resetCfgBtn.Click += (_, _) =>
        {
            if (document.Error != null) LoadConfigAction(restore: true);
            else ResetDefaultsAction();
        };
        Grid.SetColumn(resetCfgBtn, 1);
        cfgActions.Children.Add(resetCfgBtn);

        buildBtn = new Button { Content = "本地重新编译", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 7, 10, 7) };
        buildBtn.Click += async (_, _) => await BuildActionAsync();
        Grid.SetColumn(buildBtn, 3);
        cfgActions.Children.Add(buildBtn);

        shortcutBtn = new Button { Content = "刷新桌面快捷方式", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 7, 10, 7) };
        shortcutBtn.Click += async (_, _) => await CreateShortcutActionAsync();
        Grid.SetColumn(shortcutBtn, 4);
        cfgActions.Children.Add(shortcutBtn);

        cfgBody.Children.Add(cfgActions);
        right.Children.Add(Palette.CardBox(cfgBody, new Thickness(0)));

        Grid.SetColumn(right, 2);
        columns.Children.Add(right);
        scroll.Content = columns;
        Grid.SetRow(scroll, 2);
        shell.Children.Add(scroll);

        // ── Bottom Log Console ──
        var logShell = new Border
        {
            Background = Palette.TopBar,
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(18, 8, 18, 10)
        };
        var logGrid = new Grid();
        logGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        logGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var logHeader = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        logHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        logHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        logHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        logHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        logHeader.Children.Add(new TextBlock
        {
            Text = "运行日志与诊断输出",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Palette.Mute,
            VerticalAlignment = VerticalAlignment.Center
        });
        var gpuBtn = new Button { Content = "绑定核显省显存", Padding = new Thickness(8, 3, 8, 3), FontSize = 11.5, Margin = new Thickness(0, 0, 6, 0), ToolTip = "复制启动器程序路径并打开 Windows 显示卡设置，将其设为节能（核显）" };
        gpuBtn.Click += (_, _) => OpenGraphicsSettings();
        Grid.SetColumn(gpuBtn, 1);
        logHeader.Children.Add(gpuBtn);
        var openLogsBtn = new Button { Content = "打开日志目录", Padding = new Thickness(8, 3, 8, 3), FontSize = 11.5, Margin = new Thickness(0, 0, 6, 0) };
        openLogsBtn.Click += (_, _) => ProcessControl.OpenFolder(IOPath.Combine(root, ".local"));
        Grid.SetColumn(openLogsBtn, 2);
        logHeader.Children.Add(openLogsBtn);
        var clearLogBtn = new Button { Content = "清空", Padding = new Thickness(8, 3, 8, 3), FontSize = 11.5 };
        clearLogBtn.Click += (_, _) => logBox?.Clear();
        Grid.SetColumn(clearLogBtn, 3);
        logHeader.Children.Add(clearLogBtn);
        logGrid.Children.Add(logHeader);

        logBox = new TextBox
        {
            IsReadOnly = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = Palette.Mono,
            FontSize = 11.5,
            Background = Palette.InputBg,
            Foreground = Palette.Mute,
            BorderBrush = Palette.Line,
            Padding = new Thickness(8, 6, 8, 6),
            VerticalContentAlignment = VerticalAlignment.Top
        };
        Grid.SetRow(logBox, 1);
        logGrid.Children.Add(logBox);
        logShell.Child = logGrid;
        Grid.SetRow(logShell, 3);
        shell.Children.Add(logShell);

        Content = shell;

        ApplyModeVisuals();
        ApplyDirtVisuals();
        UpdateLanEnabled();
        dirtyConfig = false;
        UpdateControlsState();

        if (document.Error != null) ShowBanner(document.Error, "red");
        AppendLog(preview ? "启动器预览 · 默认设置" : "启动器就绪");

        pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        pollTimer.Tick += async (_, _) => await RefreshLiveAsync();
        Loaded += async (_, _) =>
        {
            if (preview) { ApplyLiveStatus(savedConfig.Port); return; }
            await RefreshLiveAsync();
            pollTimer.Start();
        };
        Closing += async (_, e) =>
        {
            if (preview) return;
            if (busy) { e.Cancel = true; return; }
            pollTimer.Stop();
            SavePrefsSilent();
            if (keepRunningCheck.IsChecked != true && IsServerRunning())
            {
                e.Cancel = true;
                await StopServerActionAsync();
                if (IsServerRunning()) pollTimer.Start();
                else Close();
            }
        };
        Closed += (_, _) =>
        {
            nativeDashboard?.Close();
            ctl.Dispose();
        };
    }

    private Border BuildModeCard(LaunchMode mode, string title, string desc, Thickness margin)
    {
        var inner = new StackPanel();
        inner.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Palette.Ink,
            Margin = new Thickness(0, 0, 0, 4)
        });
        inner.Children.Add(new TextBlock
        {
            Text = desc,
            FontSize = 11.2,
            Foreground = Palette.Mute,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 16
        });
        var card = new Border
        {
            Background = Palette.InputBg,
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 9, 10, 9),
            Margin = margin,
            Cursor = System.Windows.Input.Cursors.Hand,
            Child = inner
        };
        card.MouseLeftButtonUp += (_, _) =>
        {
            if (busy) return;
            selectedMode = mode;
            ApplyModeVisuals();
            SavePrefsSilent();
            UpdateControlsState();
        };
        modeCards[mode] = card;
        return card;
    }

    private void AddQuickButton(UniformGrid grid, string label, string route, bool isPrimary, string? tooltip = null)
        => AddQuickAction(grid, label, () => OpenRoute(route), isPrimary, tooltip);

    private void AddQuickAction(UniformGrid grid, string label, Action action, bool isPrimary, string? tooltip = null)
    {
        var btn = new Button
        {
            Content = label,
            Margin = new Thickness(3),
            Padding = new Thickness(6, 8, 6, 8),
            FontSize = 12,
            ToolTip = tooltip
        };
        if (isPrimary)
        {
            btn.BorderBrush = Palette.BlueLine;
            btn.Background = Palette.BlueTint;
        }
        btn.Click += (_, _) => action();
        quickRouteButtons.Add(btn);
        grid.Children.Add(btn);
    }

    private void AddDirtButton(UniformGrid grid, string value, string label)
    {
        var btn = new Button
        {
            Content = label,
            Margin = new Thickness(0, 0, 4, 0),
            Padding = new Thickness(4, 6, 4, 6),
            FontSize = 11.5
        };
        btn.Click += (_, _) =>
        {
            selectedDirtGame = string.IsNullOrEmpty(value) ? null : value;
            ApplyDirtVisuals();
            MarkDirty();
        };
        dirtButtons[value] = btn;
        grid.Children.Add(btn);
    }

    private static TextBlock FieldLabel(string text) => new()
    {
        Text = text,
        FontSize = 11.5,
        Foreground = Palette.Mute,
        Margin = new Thickness(0, 0, 0, 4)
    };

    private void ApplyModeVisuals()
    {
        foreach (var (mode, card) in modeCards)
        {
            bool active = mode == selectedMode;
            card.Background = active ? Palette.RedTint : Palette.InputBg;
            card.BorderBrush = active ? Palette.Red : Palette.Line;
        }
        replayRow.Visibility = selectedMode == LaunchMode.Replay ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyDirtVisuals()
    {
        var current = selectedDirtGame ?? "";
        foreach (var (key, btn) in dirtButtons)
        {
            bool active = key == current;
            btn.Background = active ? Palette.BlueTint : Palette.Raised;
            btn.BorderBrush = active ? Palette.Blue : Palette.Line;
            btn.Foreground = active ? Palette.Blue : Palette.Ink;
        }
        dirtPortBox.IsEnabled = !string.IsNullOrEmpty(selectedDirtGame);
        dirtPortBox.Opacity = dirtPortBox.IsEnabled ? 1.0 : 0.45;
    }

    private void UpdateLanEnabled()
    {
        bool on = lanCheck.IsChecked == true;
        lanFieldsGrid.IsEnabled = on;
        lanFieldsGrid.Opacity = on ? 1.0 : 0.45;
    }

    private void MarkDirty()
    {
        dirtyConfig = true;
        UpdateControlsState();
    }

    private bool IsServerRunning() => latestLive?.Reachable == true || latestTracked != null;
    private string? ActiveInstance() => latestTracked?.Instance ?? latestLive?.Instance;

    private int ActivePort()
    {
        if (latestTracked != null) return latestTracked.Port;
        if (int.TryParse(Environment.GetEnvironmentVariable("NAGI_PORT"), out int p) &&
            p is >= 1024 and <= 65535) return p;
        return savedConfig.Port;
    }

    private bool ModeDiffersFromRunning()
    {
        if (latestLive?.Reachable != true) return false;
        return !string.Equals(latestLive.Mode, selectedMode.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateControlsState()
    {
        bool running = IsServerRunning();
        bool needRestart = running && (dirtyConfig || restartPending || ModeDiffersFromRunning());
        bool invalid = document.Error != null;
        primaryBtn.IsEnabled = !busy && (!invalid || (running && !needRestart));
        primaryBtn.Content = busy ? "处理中…"
            : needRestart ? "保存并重启服务"
            : running ? "打开驾驶主屏"
            : selectedMode == LaunchMode.Demo ? "启动 DEMO 模式"
            : selectedMode == LaunchMode.Replay ? "启动录像回放"
            : "启动真实练习服务";

        restartBtn.IsEnabled = !busy && running && !invalid;
        stopBtn.IsEnabled = !busy && running;
        saveCfgBtn.Content = invalid ? "重新载入" : "保存配置";
        saveCfgBtn.IsEnabled = !busy && (invalid || dirtyConfig);
        resetCfgBtn.Content = invalid ? "恢复备份" : "恢复默认";
        resetCfgBtn.IsEnabled = !busy && (!invalid || document.CanRestore);
        buildBtn.IsEnabled = !busy && !invalid;
        simHubInstallBtn.IsEnabled = !busy;
        shortcutBtn.IsEnabled = !busy;

        foreach (var btn in quickRouteButtons)
            btn.IsEnabled = running;
        copyObsBtn.IsEnabled = true;
    }

    private void ShowBanner(string? text, string tone = "blue")
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            bannerBox.Visibility = Visibility.Collapsed;
            return;
        }
        bannerText.Text = text;
        (bannerBox.Background, bannerBox.BorderBrush, bannerText.Foreground) = tone switch
        {
            "green" => (Palette.GreenTint, Palette.GreenLine, Palette.Green),
            "amber" => (Palette.AmberTint, Palette.AmberLine, Palette.Amber),
            "red" => (Palette.RedTint, Palette.Red, Palette.Red),
            _ => (Palette.BlueTint, Palette.BlueLine, Palette.Blue)
        };
        bannerBox.Visibility = Visibility.Visible;
    }

    private void AppendLog(string message)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => AppendLog(message));
            return;
        }
        string line = preview ? message + Environment.NewLine : $"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}";
        logBox.AppendText(line);
        if (logBox.LineCount > 400)
        {
            int cut = logBox.Text.IndexOf('\n', logBox.Text.Length / 3);
            if (cut > 0) logBox.Text = logBox.Text[(cut + 1)..];
        }
        logBox.ScrollToEnd();
    }

    private ServerConfig? TryReadConfigFromUi(out string? error)
    {
        if (!int.TryParse(portBox.Text.Trim(), out int port))
        {
            error = "服务端口必须是整数。";
            return null;
        }
        if (!int.TryParse(hzBox.Text.Trim(), out int hz))
        {
            error = "采样上限必须是 1–60 之间的整数。";
            return null;
        }
        if (!int.TryParse(dirtPortBox.Text.Trim(), out int dirtPort))
        {
            error = "DiRT UDP 端口必须是整数。";
            return null;
        }
        if (!int.TryParse(lanPortBox.Text.Trim(), out int lanPort))
        {
            error = "局域网叠层端口必须是整数。";
            return null;
        }
        string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        var cfg = new ServerConfig
        {
            DataDirectory = dataDirBox.Text.Trim(),
            Port = port,
            SampleHz = hz,
            SimHub = simHubCheck.IsChecked == true,
            DirtGame = selectedDirtGame,
            DirtPort = dirtPort,
            Viewer = new ViewerConfig(
                Enabled: lanCheck.IsChecked == true,
                BindAddress: NullIfEmpty(lanBindBox.Text),
                ViewerAddress: NullIfEmpty(lanViewerBox.Text),
                Port: lanPort)
        };
        error = ConfigStore.Validate(cfg, selectedMode, replayPathBox.Text.Trim(), root);
        return error == null ? cfg : null;
    }

    private void SavePrefsSilent()
    {
        if (preview) return;
        prefs = prefs with
        {
            LastMode = selectedMode.ToString(),
            LastReplayPath = string.IsNullOrWhiteSpace(replayPathBox.Text) ? null : replayPathBox.Text.Trim(),
            AutoOpenDashboard = autoOpenCheck.IsChecked == true,
            PreferNativeDashboard = preferNativeCheck.IsChecked == true,
            StandaloneAppWindow = appWindowCheck.IsChecked == true,
            KeepRunningOnClose = keepRunningCheck.IsChecked == true
        };
        try { ConfigStore.SavePrefs(root, prefs); } catch { }
    }

    private void UpdatePrefs(Func<LauncherPrefs, LauncherPrefs> transform)
    {
        if (preview) return;
        prefs = transform(prefs);
        try { ConfigStore.SavePrefs(root, prefs); } catch { }
    }

    private bool SaveConfigAction(bool silentSuccess = false)
    {
        var cfg = TryReadConfigFromUi(out var err);
        if (cfg == null)
        {
            ShowBanner(err, "red");
            AppendLog("配置校验失败：" + err);
            return false;
        }
        try
        {
            document.Save(cfg);
            restartPending |= IsServerRunning() && savedConfig != cfg;
            savedConfig = cfg;
            dirtyConfig = false;
            UpdateControlsState();
            if (!silentSuccess)
            {
                string tip = IsServerRunning() ? "配置已保存到 config/config.json，点击“重启服务”立即生效。" : "配置已保存到 config/config.json。";
                ShowBanner(tip, "green");
                AppendLog(tip);
            }
            return true;
        }
        catch (Exception ex)
        {
            UpdateControlsState();
            ShowBanner("保存配置失败：" + ex.Message, "red");
            AppendLog("保存配置失败：" + ex.Message);
            return false;
        }
    }

    private void LoadConfigAction(bool restore)
    {
        try
        {
            if (restore)
            {
                if (MessageBox.Show(this, "将恢复上次备份，现有文件将保留在 .local 目录。", "恢复配置",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                document.Restore();
            }
            else document.Reload();
            if (document.Error != null) { ShowBanner(document.Error, "red"); return; }
            restartPending |= IsServerRunning() && savedConfig != document.Value;
            savedConfig = document.Value;
            FillConfig(savedConfig);
            dirtyConfig = false;
            ShowBanner(restore ? "配置备份已恢复，原文件已保留。" : "已重新载入本机配置。", "green");
        }
        catch (Exception ex) { ShowBanner("恢复失败，当前配置已保留。" + ex.Message, "red"); }
        finally { UpdateControlsState(); }
    }

    private void ResetDefaultsAction()
    {
        FillConfig(new ServerConfig());
        MarkDirty();
        ShowBanner("已恢复默认参数，点击“保存配置”或“启动/重启服务”生效。", "amber");
    }

    private void FillConfig(ServerConfig def)
    {
        portBox.Text = def.Port.ToString();
        hzBox.Text = def.SampleHz.ToString();
        dataDirBox.Text = def.DataDirectory;
        simHubCheck.IsChecked = def.SimHub;
        selectedDirtGame = def.DirtGame;
        dirtPortBox.Text = def.DirtPort.ToString();
        lanCheck.IsChecked = def.Viewer.Enabled;
        lanBindBox.Text = def.Viewer.BindAddress ?? "";
        lanViewerBox.Text = def.Viewer.ViewerAddress ?? "";
        lanPortBox.Text = def.Viewer.Port.ToString();
        ApplyDirtVisuals();
        UpdateLanEnabled();
    }

    private async Task RefreshLiveAsync()
    {
        var tracked = ConfigStore.ReadTrackedServer(root);
        latestTracked = ProcessControl.IsTracked(tracked) ? tracked : null;
        int port = ActivePort();
        latestLive = await ctl.ProbeAsync(port);
        ApplyLiveStatus(port);
        UpdateControlsState();
    }

    private void ApplyLiveStatus(int port)
    {
        if (latestLive is { Reachable: true } lv)
        {
            string modeZh = lv.Mode switch { "Demo" => "DEMO 演示", "Replay" => "录像回放", _ => "真实练习" };
            string phaseZh = lv.Phase switch
            {
                "Live" => "实时",
                "Paused" => "已暂停",
                "Waiting" => "等待游戏",
                "Disconnected" => "数据源断开",
                "Replay" => "游戏回放",
                _ => lv.Phase ?? "运行中"
            };
            bool isDemo = string.Equals(lv.Mode, "Demo", StringComparison.OrdinalIgnoreCase);
            statusDot.Fill = isDemo ? Palette.Amber : Palette.Green;
            statusText.Foreground = isDemo ? Palette.Amber : Palette.Green;
            statusBadge.Background = isDemo ? Palette.AmberTint : Palette.GreenTint;
            statusBadge.BorderBrush = isDemo ? Palette.AmberLine : Palette.GreenLine;
            statusText.Text = $"运行中 · {modeZh}";

            var parts = new List<string> { $"127.0.0.1:{port}" };
            if (latestTracked is { Pid: > 0 }) parts.Add($"PID {latestTracked.Pid}");
            parts.Add(phaseZh);
            if (lv.Recording) parts.Add("录制中");
            if (lv.PollHz is > 0) parts.Add($"{lv.PollHz:0.0} Hz");
            if (!string.IsNullOrWhiteSpace(lv.Track)) parts.Add(lv.Track);
            if (lv.ChallengeArmed)
            {
                var status = lv.Entry switch
                {
                    "Active" => "正式计圈",
                    "WrongCar" => "非白名单 GT3，本场不计入",
                    "WrongSource" => "需要 EVO 直连，本场不计入",
                    "WrongLayout" => "需要纽博格林 GP 布局，本场不计入",
                    "Waiting" => "挑战待命",
                    "Practice" => "本场普通练习",
                    _ => "暂无法确认计圈状态"
                };
                parts.Add($"{status} · 有效 {lv.ChallengeCount}/{lv.ChallengeTarget}");
            }
            liveMetaText.Text = string.Join(" · ", parts);

            string signature = $"{lv.Mode}|{lv.Phase}|{lv.Recording}|{latestTracked?.Pid}";
            if (signature != lastLogState)
            {
                lastLogState = signature;
                AppendLog($"服务状态：{modeZh} · {phaseZh}" + (lv.Recording ? "（正在录制）" : ""));
            }
        }
        else if (latestTracked != null)
        {
            statusDot.Fill = Palette.Amber;
            statusText.Foreground = Palette.Amber;
            statusBadge.Background = Palette.AmberTint;
            statusBadge.BorderBrush = Palette.AmberLine;
            statusText.Text = "启动中 / 过渡态";
            liveMetaText.Text = $"PID {latestTracked.Pid} · 端口 {latestTracked.Port}";
        }
        else
        {
            statusDot.Fill = Palette.Mute;
            statusText.Foreground = Palette.Mute;
            statusBadge.Background = Palette.Raised;
            statusBadge.BorderBrush = Palette.Line;
            statusText.Text = "服务未启动";
            liveMetaText.Text = $"目标端口 127.0.0.1:{port} · 选择模式后一键启动";
            lastLogState = "offline";
        }
    }

    private async Task PrimaryActionAsync()
    {
        if (busy) return;
        bool running = IsServerRunning();
        if (running && !dirtyConfig && !restartPending && !ModeDiffersFromRunning())
        {
            OpenDashboardPreferred();
            return;
        }
        if (running)
        {
            await RestartServerAsync();
            return;
        }
        await StartServerActionAsync();
    }

    private async Task StartServerActionAsync()
    {
        if (!SaveConfigAction(silentSuccess: true)) return;
        SavePrefsSilent();
        await RunBusyAsync("正在启动 Nagi Motorsport 服务…", async () =>
        {
            AppendLog($"正在启动 {selectedMode} 模式（端口 {savedConfig.Port}）…");
            var (ok, output) = await ctl.StartServerAsync(selectedMode, replayPathBox.Text.Trim(), AppendLog);
            await RefreshLiveAsync();
            if (!ok)
            {
                ShowBanner("启动失败，请查看下方日志。", "red");
                if (!string.IsNullOrWhiteSpace(output)) AppendLog(output);
                return;
            }
            restartPending = false;
            ShowBanner($"服务已启动（{selectedMode}，端口 {ActivePort()}）。", "green");
            if (autoOpenCheck.IsChecked == true)
                OpenDashboardPreferred();
        });
    }

    private async Task RestartServerAsync()
    {
        var port = ActivePort();
        var instance = ActiveInstance();
        if (!SaveConfigAction(silentSuccess: true)) return;
        SavePrefsSilent();
        await RunBusyAsync("正在重启服务以应用新模式与配置…", async () =>
        {
            AppendLog("正在停止旧服务实例…");
            var (stopped, msg, _) = await ctl.StopServerAsync(port, instance, false, AppendLog);
            AppendLog(msg);
            if (!stopped)
            {
                ShowBanner(msg, "red");
                return;
            }
            AppendLog($"正在按 {selectedMode} 模式重新启动（端口 {savedConfig.Port}）…");
            var (ok, _) = await ctl.StartServerAsync(selectedMode, replayPathBox.Text.Trim(), AppendLog);
            await RefreshLiveAsync();
            if (!ok)
            {
                ShowBanner("重启失败，请查看下方日志。", "red");
                return;
            }
            restartPending = false;
            ShowBanner($"服务已重启（{selectedMode}，端口 {ActivePort()}）。", "green");
            if (autoOpenCheck.IsChecked == true)
                OpenDashboardPreferred();
        });
    }

    private async Task StopServerActionAsync()
    {
        await RunBusyAsync("正在优雅停止后台服务…", async () =>
        {
            var instance = ActiveInstance();
            var port = ActivePort();
            var (ok, msg, canForce) = await ctl.StopServerAsync(port, instance, false, AppendLog);
            if (canForce)
            {
                var confirm = MessageBox.Show(this, msg + "\n\n强制退出可能丢失最后一个未写入的数据块。仍要继续吗？", "停止服务",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                if (confirm == MessageBoxResult.Yes)
                    (ok, msg, _) = await ctl.StopServerAsync(port, instance, true, AppendLog);
            }
            await RefreshLiveAsync();
            ShowBanner(msg, ok ? "green" : "red");
            AppendLog(msg);
        });
    }

    private async Task BuildActionAsync()
    {
        bool wasRunning = IsServerRunning();
        if (wasRunning && !SaveConfigAction(silentSuccess: true)) return;
        await RunBusyAsync("正在执行本地重新编译（Web + Server）…", async () =>
        {
            if (wasRunning)
            {
                AppendLog("检测到后台服务运行中，编译前先优雅停止服务…");
                var (stopped, msg, _) = await ctl.StopServerAsync(ActivePort(), ActiveInstance(), false, AppendLog);
                AppendLog(msg);
                if (!stopped)
                {
                    ShowBanner("无法停止当前运行的服务，编译已取消。", "red");
                    return;
                }
            }
            var (ok, _) = await ctl.BuildAsync(AppendLog);
            if (!ok)
            {
                ShowBanner("本地编译失败，请查看下方日志。", "red");
                return;
            }
            AppendLog("本地编译成功。");
            if (wasRunning)
            {
                AppendLog("正在恢复启动服务…");
                var (restarted, _) = await ctl.StartServerAsync(selectedMode, replayPathBox.Text.Trim(), AppendLog);
                if (restarted) restartPending = false;
                await RefreshLiveAsync();
                ShowBanner(restarted ? "本地编译完成，服务已自动恢复运行。" : "本地编译完成，但自动重启服务失败。", restarted ? "green" : "amber");
            }
            else
            {
                ShowBanner("本地编译完成，可以点击“启动服务”。", "green");
            }
        });
    }

    private async Task InstallSimHubActionAsync()
    {
        await RunBusyAsync("正在编译/安装 SimHub 桥接插件…", async () =>
        {
            var (ok, _) = await ctl.InstallSimHubBridgeAsync(buildOnly: false, AppendLog);
            ShowBanner(ok ? "SimHub 桥接插件处理完成。" : "未能自动定位 SimHub 安装目录或编译失败，请查看日志。", ok ? "green" : "amber");
        });
    }

    private async Task CreateShortcutActionAsync()
    {
        await RunBusyAsync("正在创建/刷新桌面快捷方式…", async () =>
        {
            var (ok, _) = await ctl.CreateDesktopShortcutAsync(AppendLog);
            ShowBanner(ok ? "桌面快捷方式「Nagi Motorsport」已更新。" : "创建桌面快捷方式失败，请查看日志。", ok ? "green" : "red");
        });
    }

    private async Task RunBusyAsync(string statusMessage, Func<Task> work)
    {
        busy = true;
        ShowBanner(statusMessage, "blue");
        UpdateControlsState();
        try
        {
            await work();
        }
        finally
        {
            busy = false;
            UpdateControlsState();
        }
    }

    private void OpenDashboardPreferred()
    {
        if (preferNativeCheck.IsChecked == true)
        {
            OpenNativeDashboard();
            return;
        }
        OpenRoute("/dashboard");
    }

    private void OpenNativeDashboard()
    {
        int port = ActivePort();
        if (nativeDashboard != null && nativeDashboard.IsLoaded)
        {
            if (nativeDashboard.WindowState == WindowState.Minimized)
                nativeDashboard.WindowState = WindowState.Normal;
            nativeDashboard.Activate();
            return;
        }
        nativeDashboard = new NativeDashboardWindow(port, () =>
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }, prefs, UpdatePrefs);
        nativeDashboard.Closed += (_, _) => nativeDashboard = null;
        nativeDashboard.Show();
        AppendLog($"已打开原生 WPF 驾驶工作站（ws://127.0.0.1:{port}/ws/driver，零浏览器套壳）");
    }

    private void OpenGraphicsSettings()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath))
                Clipboard.SetText(exePath);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "ms-settings:display-advancedgraphics",
                UseShellExecute = true
            });
            ShowBanner("已复制启动器程序路径并打开 Windows 显示卡设置：点击“添加桌面应用”粘贴路径，选择“节能（核显）”即可 0 占独显 VRAM。", "green");
            AppendLog("已打开 Windows 显示卡设置，并将本程序路径复制到剪贴板。");
        }
        catch (Exception ex)
        {
            ShowBanner("无法打开系统显示卡设置：" + ex.Message, "amber");
        }
    }

    private void OpenRoute(string route)
    {
        if (route == "/dashboard" && preferNativeCheck.IsChecked == true)
        {
            OpenNativeDashboard();
            return;
        }
        string url = $"http://127.0.0.1:{ActivePort()}{route}";
        try
        {
            ProcessControl.OpenUrl(url, appWindowCheck.IsChecked == true && route != "/overlay");
            AppendLog($"已打开：{url}");
        }
        catch (Exception ex)
        {
            ShowBanner("打开页面失败：" + ex.Message, "red");
        }
    }

    private void CopyObsUrl()
    {
        string url = savedConfig.Viewer.Enabled && !string.IsNullOrWhiteSpace(savedConfig.Viewer.BindAddress)
            ? $"http://{savedConfig.Viewer.BindAddress}:{savedConfig.Viewer.Port}/overlay"
            : $"http://127.0.0.1:{ActivePort()}/overlay";
        try
        {
            Clipboard.SetText(url);
            ShowBanner($"已复制 OBS 透明叠层地址：{url}（OBS 浏览器源设为 1920×1080，背景自动全透明）", "green");
            AppendLog($"已复制 OBS 叠层地址：{url}");
        }
        catch (Exception ex)
        {
            ShowBanner("复制剪贴板失败：" + ex.Message, "red");
        }
    }

    private void OpenDataDirectory()
    {
        string rel = string.IsNullOrWhiteSpace(dataDirBox.Text) ? "data" : dataDirBox.Text.Trim();
        string full = IOPath.IsPathRooted(rel) ? rel : IOPath.Combine(root, rel);
        try
        {
            ProcessControl.OpenFolder(full);
            AppendLog($"已打开数据目录：{rel}");
        }
        catch (Exception ex)
        {
            ShowBanner("打开目录失败：" + ex.Message, "red");
        }
    }

    private void DetectLocalIp()
    {
        var ip = ConfigStore.DetectPrivateIpv4();
        if (ip == null)
        {
            ShowBanner("未检测到活跃的私网 IPv4 地址。", "amber");
            return;
        }
        lanBindBox.Text = ip;
        if (lanCheck.IsChecked != true)
        {
            lanCheck.IsChecked = true;
            UpdateLanEnabled();
        }
        MarkDirty();
        ShowBanner("已自动填入本机私网 IPv4，请再填写接收端设备私网 IPv4 后保存。", "green");
    }

    private void PickReplayFile()
    {
        string initial = IOPath.Combine(root, savedConfig.DataDirectory, "practice", "runs");
        var dlg = new OpenFileDialog
        {
            Title = "选择 L0 原始遥测录像文件 (.nagi)",
            Filter = "Nagi 原始遥测块 (*.nagi)|*.nagi|所有文件 (*.*)|*.*",
            InitialDirectory = Directory.Exists(initial) ? initial : root
        };
        if (dlg.ShowDialog(this) == true)
        {
            replayPathBox.Text = dlg.FileName;
            SavePrefsSilent();
        }
    }

    private void PickReplayFolder()
    {
        string initial = IOPath.Combine(root, savedConfig.DataDirectory, "practice", "runs");
        var dlg = new OpenFolderDialog
        {
            Title = "选择包含 .nagi 遥测块的会话目录",
            InitialDirectory = Directory.Exists(initial) ? initial : root
        };
        if (dlg.ShowDialog(this) == true)
        {
            replayPathBox.Text = dlg.FolderName;
            SavePrefsSilent();
        }
    }

    public void CaptureWindowPng(string outputPath)
    {
        UpdateLayout();
        int width = Math.Max(1, (int)Math.Round(ActualWidth));
        int height = Math.Max(1, (int)Math.Round(ActualHeight));
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(this);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        Directory.CreateDirectory(IOPath.GetDirectoryName(outputPath)!);
        using var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
        enc.Save(fs);
    }
}
