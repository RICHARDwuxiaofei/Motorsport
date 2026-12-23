using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using IOPath = System.IO.Path;

namespace Nagi.Launcher;

internal sealed class NativeDashboardWindow : Window
{
    private readonly TelemetryClient client;
    private readonly DispatcherTimer renderTimer;
    private readonly Action? onReturnLauncher;
    private readonly Action<Func<LauncherPrefs, LauncherPrefs>>? savePrefs;
    private readonly bool restoreFullscreen;
    private long lastRenderedRev = -1;
    private bool highRefresh;
    private bool imperial;
    private bool isFullscreen;
    private Rect normalBounds;
    private WindowStyle savedStyle;
    private WindowState savedState;
    private ResizeMode savedResize;

    // Header
    private readonly TextBlock trackTitle;
    private readonly TextBlock carSubtitle;
    private readonly Border modeBadge;
    private readonly TextBlock modeBadgeText;
    private readonly Border phaseBadge;
    private readonly Ellipse phaseDot;
    private readonly TextBlock phaseText;
    private readonly Border recBadge;
    private readonly Button unitBtn;
    private readonly Button fpsBtn;

    // Speed / Gear / RPM LEDs
    private readonly Border[] rpmLeds = new Border[24];
    private readonly TextBlock speedDigits;
    private readonly TextBlock speedUnitText;
    private readonly TextBlock gearDigits;
    private readonly TextBlock rpmDigits;

    // Lap timer & delta
    private readonly TextBlock lapNumText;
    private readonly Border validBadge;
    private readonly TextBlock validText;
    private readonly TextBlock timerDigits;
    private readonly Border deltaNegFill;
    private readonly Border deltaPosFill;
    private readonly TextBlock deltaDigits;
    private readonly TextBlock[] sectorTexts = new TextBlock[3];

    // Best times & challenge
    private readonly TextBlock pbText;
    private readonly TextBlock sessionBestText;
    private readonly TextBlock todayBestText;
    private readonly TextBlock lastLapText;
    private readonly TextBlock challengeTitleText;
    private readonly TextBlock challengeDigitsText;
    private readonly Border challengeBarFill;
    private readonly TextBlock challengeSubText;

    // Inputs & aids
    private readonly Border throttleFill;
    private readonly TextBlock throttlePct;
    private readonly Border brakeFill;
    private readonly TextBlock brakePct;
    private readonly Border clutchFill;
    private readonly TextBlock clutchPct;
    private readonly Border steerNegFill;
    private readonly Border steerPosFill;
    private readonly TextBlock steerDegText;
    private readonly Border tcLamp;
    private readonly TextBlock tcLampText;
    private readonly Border absLamp;
    private readonly TextBlock absLampText;
    private readonly TextBlock setupSummaryText;

    // Tyres & vehicle
    private readonly Border[] wheelCards = new Border[4];
    private readonly TextBlock[] wheelTempTexts = new TextBlock[4];
    private readonly TextBlock[] wheelPsiTexts = new TextBlock[4];
    private readonly TextBlock[] wheelBrakeTexts = new TextBlock[4];
    private readonly TextBlock vehicleMetaText;

    // Track map & curve
    private readonly TextBlock mapStatusText;
    private readonly TrackMapCanvas trackMap;
    private readonly TextBlock speedLegendText;
    private readonly TelemetryCurveCanvas curveCanvas;

    // Footer diagnostics
    private readonly TextBlock footerText;

    public NativeDashboardWindow(int port, Action? returnToLauncher = null, LauncherPrefs? initialPrefs = null, Action<Func<LauncherPrefs, LauncherPrefs>>? updatePrefs = null)
    {
        onReturnLauncher = returnToLauncher;
        savePrefs = updatePrefs;
        highRefresh = initialPrefs?.DashboardHighFps ?? false;
        imperial = initialPrefs?.DashboardImperial ?? false;
        restoreFullscreen = initialPrefs?.DashboardFullscreen ?? false;
        client = new TelemetryClient(port);

        Title = "Nagi Motorsport · 原生驾驶工作站";
        Width = 1480;
        Height = 860;
        MinWidth = 1120;
        MinHeight = 680;
        var restored = initialPrefs == null ? null : ConfigStore.ClampWindowRect(
            initialPrefs.DashboardLeft, initialPrefs.DashboardTop,
            initialPrefs.DashboardWidth, initialPrefs.DashboardHeight,
            SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight,
            MinWidth, MinHeight);
        if (restored is { } r)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = r.Left;
            Top = r.Top;
            Width = r.Width;
            Height = r.Height;
            normalBounds = new Rect(r.Left, r.Top, r.Width, r.Height);
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            normalBounds = Rect.Empty;
        }
        Background = Palette.Bg;
        Foreground = Palette.Ink;
        FontFamily = Palette.Sans;
        Icon = IconFactory.RenderLogo(64);
        Resources.MergedDictionaries.Add(Palette.BuildTheme());
        Palette.EnableDarkTitleBar(this);

        var root = new Grid { Background = Palette.Bg };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.12, GridUnitType.Star) }); // Row 1: Speed / Timer / Best+Challenge
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.18, GridUnitType.Star) }); // Row 2: Inputs / Tyres / Map
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.95, GridUnitType.Star) }); // Row 3: Telemetry curve
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

        // ── Header ──
        var header = new Border
        {
            Background = Palette.TopBar,
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(16, 10, 16, 10)
        };
        var hGrid = new Grid();
        hGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftHead = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        leftHead.Children.Add(new Image { Source = IconFactory.RenderLogo(44), Width = 30, Height = 30, Margin = new Thickness(0, 0, 10, 0) });
        var brandCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        trackTitle = new TextBlock { Text = "等待数据源连接…", FontSize = 15.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
        carSubtitle = new TextBlock { Text = "NAGI MOTORSPORT · 原生低显存模式（无浏览器套壳）", FontFamily = Palette.Mono, FontSize = 11, Foreground = Palette.Mute };
        brandCol.Children.Add(trackTitle);
        brandCol.Children.Add(carSubtitle);
        leftHead.Children.Add(brandCol);
        hGrid.Children.Add(leftHead);

        var rightHead = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        modeBadgeText = new TextBlock { Text = "练习", FontFamily = Palette.Mono, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = Palette.Green };
        modeBadge = Badge(modeBadgeText, Palette.GreenTint, Palette.GreenLine);
        rightHead.Children.Add(modeBadge);

        phaseDot = new Ellipse { Width = 7, Height = 7, Fill = Palette.Mute, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        phaseText = new TextBlock { Text = "连接中", FontFamily = Palette.Mono, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Palette.Mute, VerticalAlignment = VerticalAlignment.Center };
        var phInner = new StackPanel { Orientation = Orientation.Horizontal };
        phInner.Children.Add(phaseDot);
        phInner.Children.Add(phaseText);
        phaseBadge = Badge(phInner, Palette.Raised, Palette.Line);
        rightHead.Children.Add(phaseBadge);

        var recDot = new Ellipse { Width = 7, Height = 7, Fill = Palette.Red, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
        var recTxt = new TextBlock { Text = "REC", FontFamily = Palette.Mono, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = Palette.Red };
        var recInner = new StackPanel { Orientation = Orientation.Horizontal };
        recInner.Children.Add(recDot);
        recInner.Children.Add(recTxt);
        recBadge = Badge(recInner, Palette.RedTint, Palette.Red);
        recBadge.Visibility = Visibility.Collapsed;
        rightHead.Children.Add(recBadge);

        unitBtn = new Button { Content = imperial ? "MPH" : "KM/H", Padding = new Thickness(9, 4, 9, 4), FontSize = 11.5, Margin = new Thickness(8, 0, 6, 0), ToolTip = "切换公制 KM/H 与英制 MPH（自动记住）" };
        unitBtn.Click += (_, _) => ToggleUnit();
        rightHead.Children.Add(unitBtn);

        fpsBtn = new Button { Content = highRefresh ? "60 FPS" : "30 FPS", Padding = new Thickness(9, 4, 9, 4), FontSize = 11.5, Margin = new Thickness(0, 0, 6, 0), ToolTip = "切换界面刷新率（30 FPS 更省核显与 CPU，自动记住）" };
        fpsBtn.Click += (_, _) => ToggleFps();
        rightHead.Children.Add(fpsBtn);

        var fullBtn = new Button { Content = "全屏 F11", Padding = new Thickness(9, 4, 9, 4), FontSize = 11.5, Margin = new Thickness(0, 0, 6, 0) };
        fullBtn.Click += (_, _) => ToggleFullscreen();
        rightHead.Children.Add(fullBtn);

        if (onReturnLauncher != null)
        {
            var backBtn = new Button { Content = "控制台", Padding = new Thickness(9, 4, 9, 4), FontSize = 11.5 };
            backBtn.Click += (_, _) => onReturnLauncher();
            rightHead.Children.Add(backBtn);
        }

        Grid.SetColumn(rightHead, 2);
        hGrid.Children.Add(rightHead);
        header.Child = hGrid;
        root.Children.Add(header);

        // ── Row 1: Speed/Gear + Timer/Delta + Best/Challenge ──
        var row1 = MakeColumns(1.12, 1.18, 1.05, new Thickness(12, 10, 12, 5));
        Grid.SetRow(row1, 1);

        // Card 1A: Speed / Gear / LED RPM
        var speedGrid = new Grid();
        speedGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        speedGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        speedGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var ledGrid = new UniformGrid { Columns = 24, Height = 12, Margin = new Thickness(0, 0, 0, 10) };
        for (int i = 0; i < 24; i++)
        {
            rpmLeds[i] = new Border
            {
                Margin = new Thickness(1.5, 0, 1.5, 0),
                CornerRadius = new CornerRadius(2),
                Background = Palette.Raised
            };
            ledGrid.Children.Add(rpmLeds[i]);
        }
        speedGrid.Children.Add(ledGrid);

        var sgMid = new Grid { VerticalAlignment = VerticalAlignment.Center };
        sgMid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sgMid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var spdCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        speedDigits = new TextBlock { Text = "N/A", FontFamily = Palette.Mono, FontSize = 62, FontWeight = FontWeights.Bold, Foreground = Brushes.White, LineHeight = 64 };
        speedUnitText = new TextBlock { Text = imperial ? "MPH · SPEED" : "KM/H · SPEED", FontFamily = Palette.Mono, FontSize = 11.5, Foreground = Palette.Mute, Margin = new Thickness(2, 2, 0, 0) };
        spdCol.Children.Add(speedDigits);
        spdCol.Children.Add(speedUnitText);
        sgMid.Children.Add(spdCol);

        gearDigits = new TextBlock
        {
            Text = "N",
            FontFamily = Palette.Mono,
            FontSize = 54,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var gearBox = new Border
        {
            Width = 88,
            Height = 88,
            CornerRadius = new CornerRadius(10),
            Background = Palette.RedDark,
            BorderBrush = Palette.Red,
            BorderThickness = new Thickness(1.5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = gearDigits
        };
        Grid.SetColumn(gearBox, 1);
        sgMid.Children.Add(gearBox);
        Grid.SetRow(sgMid, 1);
        speedGrid.Children.Add(sgMid);

        rpmDigits = new TextBlock { Text = "RPM N/A / MAX N/A", FontFamily = Palette.Mono, FontSize = 12.5, Foreground = Palette.Mute, Margin = new Thickness(0, 6, 0, 0) };
        Grid.SetRow(rpmDigits, 2);
        speedGrid.Children.Add(rpmDigits);
        row1.Children.Add(PanelCard(speedGrid));

        // Card 1B: Current Lap & Live Delta & Sectors
        var timerGrid = new Grid();
        timerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        timerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        timerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        timerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var timerHead = new Grid();
        timerHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        timerHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        lapNumText = new TextBlock { Text = "LAP —", FontFamily = Palette.Mono, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = Palette.Ink, VerticalAlignment = VerticalAlignment.Center };
        timerHead.Children.Add(lapNumText);
        validText = new TextBlock { Text = "待确认", FontFamily = Palette.Sans, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Palette.Mute };
        validBadge = Badge(validText, Palette.Raised, Palette.Line);
        Grid.SetColumn(validBadge, 1);
        timerHead.Children.Add(validBadge);
        timerGrid.Children.Add(timerHead);

        timerDigits = new TextBlock
        {
            Text = "N/A",
            FontFamily = Palette.Mono,
            FontSize = 54,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(timerDigits, 1);
        timerGrid.Children.Add(timerDigits);

        var deltaRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        deltaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        deltaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        deltaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        deltaRow.Children.Add(new TextBlock { Text = "LIVE Δ", FontFamily = Palette.Mono, FontSize = 11.5, Foreground = Palette.Mute, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });

        var deltaBar = new Grid { Height = 10, VerticalAlignment = VerticalAlignment.Center, Background = Palette.InputBg };
        deltaBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        deltaBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        deltaNegFill = new Border { Background = Palette.Green, HorizontalAlignment = HorizontalAlignment.Right, Width = 0, CornerRadius = new CornerRadius(2, 0, 0, 2) };
        deltaPosFill = new Border { Background = Palette.Red, HorizontalAlignment = HorizontalAlignment.Left, Width = 0, CornerRadius = new CornerRadius(0, 2, 2, 0) };
        deltaBar.Children.Add(deltaNegFill);
        Grid.SetColumn(deltaPosFill, 1);
        deltaBar.Children.Add(deltaPosFill);
        var deltaWrap = new Border { CornerRadius = new CornerRadius(3), BorderBrush = Palette.Line, BorderThickness = new Thickness(1), ClipToBounds = true, Child = deltaBar };
        Grid.SetColumn(deltaWrap, 1);
        deltaRow.Children.Add(deltaWrap);

        deltaDigits = new TextBlock { Text = "N/A", FontFamily = Palette.Mono, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = Palette.Mute, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Width = 72, TextAlignment = TextAlignment.Right };
        Grid.SetColumn(deltaDigits, 2);
        deltaRow.Children.Add(deltaDigits);
        Grid.SetRow(deltaRow, 2);
        timerGrid.Children.Add(deltaRow);

        var secGrid = new UniformGrid { Columns = 3 };
        for (int i = 0; i < 3; i++)
        {
            sectorTexts[i] = new TextBlock { Text = $"S{i + 1}  N/A", FontFamily = Palette.Mono, FontSize = 12, Foreground = Palette.Mute, HorizontalAlignment = HorizontalAlignment.Center };
            secGrid.Children.Add(new Border
            {
                Background = Palette.InputBg,
                BorderBrush = Palette.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(i == 0 ? 0 : 4, 0, i == 2 ? 0 : 4, 0),
                Child = sectorTexts[i]
            });
        }
        Grid.SetRow(secGrid, 3);
        timerGrid.Children.Add(secGrid);
        var card1B = PanelCard(timerGrid);
        Grid.SetColumn(card1B, 2);
        row1.Children.Add(card1B);

        // Card 1C: Best Laps & 1000-Lap Challenge
        var bestStack = new Grid();
        bestStack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        bestStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var timesList = new StackPanel();
        pbText = AddMetricRow(timesList, "历史最佳 PB", Palette.Blue);
        todayBestText = AddMetricRow(timesList, "当天最佳 TODAY", Brushes.White);
        sessionBestText = AddMetricRow(timesList, "本场最佳 SESSION", Palette.Ink);
        lastLapText = AddMetricRow(timesList, "上一圈 LAST", Palette.Mute);
        bestStack.Children.Add(timesList);

        var chBox = new Border
        {
            Background = Palette.InputBg,
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 8, 0, 0)
        };
        var chInner = new StackPanel();
        var chHead = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        chHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        chHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        challengeTitleText = new TextBlock { Text = "千圈挑战 · 有效", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Palette.Ink };
        challengeDigitsText = new TextBlock { Text = "0 / 1000", FontFamily = Palette.Mono, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
        chHead.Children.Add(challengeTitleText);
        Grid.SetColumn(challengeDigitsText, 1);
        chHead.Children.Add(challengeDigitsText);
        chInner.Children.Add(chHead);

        var chTrack = new Border { Height = 7, Background = Palette.Raised, CornerRadius = new CornerRadius(3), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 5) };
        challengeBarFill = new Border { Background = Palette.Red, HorizontalAlignment = HorizontalAlignment.Left, Width = 0, CornerRadius = new CornerRadius(3) };
        chTrack.Child = challengeBarFill;
        chInner.Children.Add(chTrack);

        challengeSubText = new TextBlock { Text = "普通练习模式 · 严格有效 0 · 完整 0", FontFamily = Palette.Mono, FontSize = 11, Foreground = Palette.Mute };
        chInner.Children.Add(challengeSubText);
        chBox.Child = chInner;
        Grid.SetRow(chBox, 1);
        bestStack.Children.Add(chBox);

        var card1C = PanelCard(bestStack);
        Grid.SetColumn(card1C, 4);
        row1.Children.Add(card1C);
        root.Children.Add(row1);

        // ── Row 2: Inputs & Aids + Tyres/Brakes/Fuel + Live Track Map ──
        var row2 = MakeColumns(1.0, 1.18, 1.17, new Thickness(12, 5, 12, 5));
        Grid.SetRow(row2, 2);

        // Card 2A: Pedals, Steering & TC/ABS
        var inGrid = new Grid();
        inGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        inGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        inGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        inGrid.Children.Add(CardHeading("输入与电控", "INPUTS · TC / ABS"));

        var barsStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        (throttleFill, throttlePct) = AddInputBar(barsStack, "油门 THR", Palette.Green);
        (brakeFill, brakePct) = AddInputBar(barsStack, "刹车 BRK", Palette.Red);
        (clutchFill, clutchPct) = AddInputBar(barsStack, "离合 CLT", Palette.Blue);

        var stRow = new Grid { Margin = new Thickness(0, 6, 0, 4) };
        stRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
        stRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        stRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        stRow.Children.Add(new TextBlock { Text = "转向 STR", FontFamily = Palette.Mono, FontSize = 11.5, Foreground = Palette.Mute, VerticalAlignment = VerticalAlignment.Center });
        var stTrack = new Grid { Height = 12, Background = Palette.InputBg };
        stTrack.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        stTrack.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        steerNegFill = new Border { Background = Palette.Amber, HorizontalAlignment = HorizontalAlignment.Right, Width = 0 };
        steerPosFill = new Border { Background = Palette.Amber, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        stTrack.Children.Add(steerNegFill);
        Grid.SetColumn(steerPosFill, 1);
        stTrack.Children.Add(steerPosFill);
        var stWrap = new Border { CornerRadius = new CornerRadius(3), BorderBrush = Palette.Line, BorderThickness = new Thickness(1), ClipToBounds = true, Child = stTrack };
        Grid.SetColumn(stWrap, 1);
        stRow.Children.Add(stWrap);
        steerDegText = new TextBlock { Text = "N/A", FontFamily = Palette.Mono, FontSize = 12, Foreground = Palette.Ink, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(steerDegText, 2);
        stRow.Children.Add(steerDegText);
        barsStack.Children.Add(stRow);
        Grid.SetRow(barsStack, 1);
        inGrid.Children.Add(barsStack);

        var aidsStack = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var lamps = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 6) };
        tcLampText = new TextBlock { Text = "TC 待机", FontFamily = Palette.Mono, FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = Palette.Mute, HorizontalAlignment = HorizontalAlignment.Center };
        tcLamp = new Border { Background = Palette.InputBg, BorderBrush = Palette.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 4, 0), Child = tcLampText };
        absLampText = new TextBlock { Text = "ABS 待机", FontFamily = Palette.Mono, FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = Palette.Mute, HorizontalAlignment = HorizontalAlignment.Center };
        absLamp = new Border { Background = Palette.InputBg, BorderBrush = Palette.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(4, 0, 0, 0), Child = absLampText };
        lamps.Children.Add(tcLamp);
        lamps.Children.Add(absLamp);
        aidsStack.Children.Add(lamps);
        setupSummaryText = new TextBlock { Text = "TC — · ABS — · BB — · MAP —", FontFamily = Palette.Mono, FontSize = 11.5, Foreground = Palette.Mute, HorizontalAlignment = HorizontalAlignment.Center };
        aidsStack.Children.Add(setupSummaryText);
        Grid.SetRow(aidsStack, 2);
        inGrid.Children.Add(aidsStack);
        row2.Children.Add(PanelCard(inGrid));

        // Card 2B: Four-Wheel Tyres, Brakes & Fuel
        var tyreGrid = new Grid();
        tyreGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        tyreGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        tyreGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        tyreGrid.Children.Add(CardHeading("轮胎 · 刹车 · 燃油", "TYRES / BRAKES / FUEL"));

        var wheels = new UniformGrid { Columns = 2, Rows = 2 };
        string[] labels = ["FL 左前", "FR 右前", "RL 左后", "RR 右后"];
        for (int i = 0; i < 4; i++)
        {
            var ws = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            ws.Children.Add(new TextBlock { Text = labels[i], FontFamily = Palette.Mono, FontSize = 11, Foreground = Palette.Mute });
            wheelTempTexts[i] = new TextBlock { Text = "N/A", FontFamily = Palette.Mono, FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Palette.Ink, Margin = new Thickness(0, 2, 0, 2) };
            wheelPsiTexts[i] = new TextBlock { Text = "PSI N/A", FontFamily = Palette.Mono, FontSize = 11.5, Foreground = Palette.Mute };
            wheelBrakeTexts[i] = new TextBlock { Text = "BRK N/A", FontFamily = Palette.Mono, FontSize = 11, Foreground = Palette.Mute };
            ws.Children.Add(wheelTempTexts[i]);
            ws.Children.Add(wheelPsiTexts[i]);
            ws.Children.Add(wheelBrakeTexts[i]);
            wheelCards[i] = new Border
            {
                Background = Palette.InputBg,
                BorderBrush = Palette.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(i % 2 == 0 ? 0 : 4, i < 2 ? 0 : 4, i % 2 == 0 ? 4 : 0, i < 2 ? 4 : 0),
                Child = ws
            };
            wheels.Children.Add(wheelCards[i]);
        }
        Grid.SetRow(wheels, 1);
        tyreGrid.Children.Add(wheels);

        vehicleMetaText = new TextBlock { Text = "燃油 N/A · 气温 N/A · 路温 N/A · 水温 N/A", FontFamily = Palette.Mono, FontSize = 11.5, Foreground = Palette.Mute, Margin = new Thickness(0, 8, 0, 0) };
        Grid.SetRow(vehicleMetaText, 2);
        tyreGrid.Children.Add(vehicleMetaText);
        var card2B = PanelCard(tyreGrid);
        Grid.SetColumn(card2B, 2);
        row2.Children.Add(card2B);

        // Card 2C: Native Track Map
        var mapGrid = new Grid();
        mapGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        mapGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var mapHead = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        mapHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mapHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        mapHead.Children.Add(new TextBlock { Text = "实时赛道地图", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Palette.Ink });
        mapStatusText = new TextBlock { Text = "等待轨迹", FontFamily = Palette.Mono, FontSize = 11, Foreground = Palette.Mute, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(mapStatusText, 1);
        mapHead.Children.Add(mapStatusText);
        mapGrid.Children.Add(mapHead);
        trackMap = new TrackMapCanvas();
        Grid.SetRow(trackMap, 1);
        mapGrid.Children.Add(trackMap);
        var card2C = PanelCard(mapGrid);
        Grid.SetColumn(card2C, 4);
        row2.Children.Add(card2C);
        root.Children.Add(row2);

        // ── Row 3: Rolling Telemetry Curve ──
        var curveWrap = new Grid { Margin = new Thickness(12, 5, 12, 10) };
        var curveInner = new Grid();
        curveInner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        curveInner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var cHead = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        cHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cHead.Children.Add(new TextBlock { Text = "实时遥测曲线（15s 滚动 · 原生矢量）", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Palette.Ink });
        var legend = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        AddLegend(legend, "油门", Palette.Green);
        AddLegend(legend, "刹车", Palette.Red);
        speedLegendText = AddLegend(legend, imperial ? "车速 mph" : "车速 km/h", Palette.Blue);
        AddLegend(legend, "转向", Palette.Amber);
        Grid.SetColumn(legend, 1);
        cHead.Children.Add(legend);
        curveInner.Children.Add(cHead);

        curveCanvas = new TelemetryCurveCanvas();
        Grid.SetRow(curveCanvas, 1);
        curveInner.Children.Add(curveCanvas);
        curveWrap.Children.Add(PanelCard(curveInner));
        Grid.SetRow(curveWrap, 3);
        root.Children.Add(curveWrap);

        // ── Footer Diagnostics Strip ──
        footerText = new TextBlock
        {
            Text = "正在连接本地 Nagi Motorsport 遥测流…",
            FontFamily = Palette.Mono,
            FontSize = 11.5,
            Foreground = Palette.Mute
        };
        var footer = new Border
        {
            Background = Palette.TopBar,
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 6, 16, 6),
            Child = footerText
        };
        Grid.SetRow(footer, 4);
        root.Children.Add(footer);

        Content = root;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F11) ToggleFullscreen();
            else if (e.Key == Key.Escape && isFullscreen) ToggleFullscreen();
        };

        renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(highRefresh ? 16 : 33) };
        renderTimer.Tick += (_, _) => RenderLatest();
        LocationChanged += (_, _) => RecordNormalBounds();
        SizeChanged += (_, _) => RecordNormalBounds();
        Loaded += (_, _) =>
        {
            RecordNormalBounds();
            if (restoreFullscreen && !isFullscreen)
                ToggleFullscreen(persist: false);
            client.Start();
            renderTimer.Start();
        };
        Closing += (_, _) => PersistState();
        Closed += (_, _) =>
        {
            renderTimer.Stop();
            client.Dispose();
        };
    }

    private void RecordNormalBounds()
    {
        if (!IsLoaded || isFullscreen || WindowState != WindowState.Normal) return;
        if (double.IsFinite(Left) && double.IsFinite(Top) && ActualWidth >= MinWidth && ActualHeight >= MinHeight)
            normalBounds = new Rect(Left, Top, ActualWidth, ActualHeight);
    }

    private void PersistState()
    {
        if (savePrefs == null) return;
        Rect bounds = !isFullscreen && WindowState == WindowState.Normal && ActualWidth >= MinWidth && ActualHeight >= MinHeight
            ? new Rect(Left, Top, ActualWidth, ActualHeight)
            : !normalBounds.IsEmpty ? normalBounds
            : RestoreBounds;
        bool validBounds = !bounds.IsEmpty && double.IsFinite(bounds.Left) && double.IsFinite(bounds.Top) &&
            bounds.Width >= MinWidth && bounds.Height >= MinHeight;
        savePrefs(p => p with
        {
            DashboardLeft = validBounds ? Math.Round(bounds.Left) : p.DashboardLeft,
            DashboardTop = validBounds ? Math.Round(bounds.Top) : p.DashboardTop,
            DashboardWidth = validBounds ? Math.Round(bounds.Width) : p.DashboardWidth,
            DashboardHeight = validBounds ? Math.Round(bounds.Height) : p.DashboardHeight,
            DashboardFullscreen = isFullscreen,
            DashboardHighFps = highRefresh,
            DashboardImperial = imperial
        });
    }

    private void ToggleUnit()
    {
        imperial = !imperial;
        unitBtn.Content = imperial ? "MPH" : "KM/H";
        speedUnitText.Text = imperial ? "MPH · SPEED" : "KM/H · SPEED";
        speedLegendText.Text = imperial ? "车速 mph" : "车速 km/h";
        PersistState();
        lastRenderedRev = -1;
        RenderLatest();
    }

    private void ToggleFps()
    {
        highRefresh = !highRefresh;
        renderTimer.Interval = TimeSpan.FromMilliseconds(highRefresh ? 16 : 33);
        fpsBtn.Content = highRefresh ? "60 FPS" : "30 FPS";
        PersistState();
    }

    private void ToggleFullscreen(bool persist = true)
    {
        if (!isFullscreen)
        {
            RecordNormalBounds();
            if (normalBounds.IsEmpty && !RestoreBounds.IsEmpty)
                normalBounds = RestoreBounds;
            savedStyle = WindowStyle;
            savedState = WindowState;
            savedResize = ResizeMode;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            isFullscreen = true;
        }
        else
        {
            WindowStyle = savedStyle;
            ResizeMode = savedResize;
            WindowState = savedState;
            isFullscreen = false;
        }
        if (persist) PersistState();
    }

    private void RenderLatest()
    {
        long rev = client.Revision;
        if (rev == lastRenderedRev) return;
        lastRenderedRev = rev;

        client.Read(s =>
        {
            // Header
            string tr = string.Join(" · ", new[] { s.Track, s.Layout }.Where(x => !string.IsNullOrWhiteSpace(x)));
            trackTitle.Text = string.IsNullOrEmpty(tr) ? "等待进入赛道…" : tr;
            string gm = s.Game == "ACEVO" ? "Assetto Corsa EVO" : s.Game == "AC" ? "Assetto Corsa" : s.Game ?? "Nagi Motorsport";
            carSubtitle.Text = string.IsNullOrWhiteSpace(s.Car) ? gm : $"{gm} · {s.Car}";

            // Mode badge
            if (s.Mode == "Demo")
            {
                modeBadgeText.Text = "DEMO";
                modeBadgeText.Foreground = Palette.Amber;
                modeBadge.Background = Palette.AmberTint;
                modeBadge.BorderBrush = Palette.AmberLine;
            }
            else if (s.Mode == "Replay")
            {
                modeBadgeText.Text = "REPLAY";
                modeBadgeText.Foreground = Palette.Blue;
                modeBadge.Background = Palette.BlueTint;
                modeBadge.BorderBrush = Palette.BlueLine;
            }
            else if (s.RunIsChallenge)
            {
                modeBadgeText.Text = "正式挑战";
                modeBadgeText.Foreground = Palette.Red;
                modeBadge.Background = Palette.RedTint;
                modeBadge.BorderBrush = Palette.Red;
            }
            else
            {
                modeBadgeText.Text = "练习";
                modeBadgeText.Foreground = Palette.Green;
                modeBadge.Background = Palette.GreenTint;
                modeBadge.BorderBrush = Palette.GreenLine;
            }

            // Phase & freeze badge
            bool frozen = s.HasDrive && (!s.Connected || s.Phase is "Disconnected" or "Waiting" or "Stale");
            if (!s.Connected)
            {
                SetPhase(frozen ? "连接中断 · 已冻结" : "正在重连…", Palette.Amber, Palette.AmberTint, Palette.AmberLine);
            }
            else if (s.Phase == "Live")
            {
                SetPhase("实时 LIVE", Palette.Green, Palette.GreenTint, Palette.GreenLine);
            }
            else if (s.Phase == "Paused")
            {
                SetPhase("已暂停 PAUSED", Palette.Amber, Palette.AmberTint, Palette.AmberLine);
            }
            else if (frozen)
            {
                SetPhase("数据源断开 · 已冻结", Palette.Amber, Palette.AmberTint, Palette.AmberLine);
            }
            else
            {
                SetPhase(s.Phase == "Waiting" ? "等待游戏" : s.Phase, Palette.Mute, Palette.Raised, Palette.Line);
            }
            recBadge.Visibility = s.Connected && s.Recording ? Visibility.Visible : Visibility.Collapsed;

            // Speed / Gear / LED RPM
            speedDigits.Text = s.Speed is { } v && double.IsFinite(v) ? Math.Round(imperial ? v * 0.62137119 : v).ToString(CultureInfo.InvariantCulture) : "N/A";
            gearDigits.Text = s.Gear switch { null => "—", -1 => "R", 0 => "N", { } g => g.ToString(CultureInfo.InvariantCulture) };
            rpmDigits.Text = $"RPM {(s.Rpm is { } r ? Math.Round(r).ToString(CultureInfo.InvariantCulture) : "N/A")}  /  MAX {(s.MaxRpm is { } m ? Math.Round(m).ToString(CultureInfo.InvariantCulture) : "N/A")}";

            double rpmRatio = s.Rpm is { } rv && s.MaxRpm is > 500 ? Math.Clamp((rv / s.MaxRpm.Value - 0.55) / 0.43, 0, 1) : 0;
            int lit = (int)Math.Round(rpmRatio * 24);
            for (int i = 0; i < 24; i++)
            {
                rpmLeds[i].Background = i >= lit ? Palette.Raised
                    : i < 14 ? Palette.Green
                    : i < 19 ? Palette.Amber
                    : i < 23 ? Palette.Red
                    : Palette.Blue;
            }

            // Lap Timer & Delta & Sectors
            lapNumText.Text = s.Lap > 0 ? $"LAP {s.Lap:D2}" : "LAP —";
            if (!s.HasDrive) SetValid("待确认", Palette.Mute, Palette.Raised, Palette.Line);
            else if (s.InPit == true) SetValid("PIT 维修区", Palette.Amber, Palette.AmberTint, Palette.AmberLine);
            else if (s.PlayerControlled == false) SetValid("非玩家", Palette.Amber, Palette.AmberTint, Palette.AmberLine);
            else if (s.LapValid == true) SetValid("有效圈", Palette.Green, Palette.GreenTint, Palette.GreenLine);
            else if (s.LapValid == false) SetValid("无效圈", Palette.Red, Palette.RedTint, Palette.Red);
            else SetValid("待确认", Palette.Amber, Palette.AmberTint, Palette.AmberLine);

            timerDigits.Text = FormatTime(s.CurrentMs);
            if (s.DeltaMs is { } dm && double.IsFinite(dm))
            {
                deltaDigits.Text = (dm < 0 ? "−" : "+") + (Math.Abs(dm) / 1000.0).ToString("0.000", CultureInfo.InvariantCulture);
                deltaDigits.Foreground = dm < 0 ? Palette.Green : dm > 0 ? Palette.Red : Palette.Ink;
                double halfW = Math.Max(0, ((FrameworkElement)deltaNegFill.Parent).ActualWidth / 2.0);
                double px = Math.Clamp(Math.Abs(dm) / 1500.0, 0, 1) * halfW;
                deltaNegFill.Width = dm < 0 ? px : 0;
                deltaPosFill.Width = dm > 0 ? px : 0;
            }
            else
            {
                deltaDigits.Text = "N/A";
                deltaDigits.Foreground = Palette.Mute;
                deltaNegFill.Width = 0;
                deltaPosFill.Width = 0;
            }

            for (int i = 0; i < 3; i++)
            {
                double? secMs = s.Splits[i] ?? s.LastSectors[i];
                sectorTexts[i].Text = $"S{i + 1}  {FormatSplit(secMs)}";
                sectorTexts[i].Foreground = s.Sector == i + 1 ? Palette.Amber : secMs.HasValue ? Palette.Ink : Palette.Mute;
            }

            // Best times & Challenge
            pbText.Text = FormatTime(s.PersonalBest);
            sessionBestText.Text = FormatTime(s.SessionBest ?? s.BestMs);
            todayBestText.Text = FormatTime(s.TodayBest);
            string ld = s.LastDelta is { } d2 ? $" ({(d2 < 0 ? "−" : "+")}{Math.Abs(d2) / 1000.0:0.000})" : "";
            lastLapText.Text = FormatTime(s.LastLap ?? s.LastMs) + ld;
            lastLapText.Foreground = s.LastDelta is < 0 ? Palette.Green : s.LastDelta is > 0 ? Palette.Red : Palette.Ink;

            bool trainingView = s.ChallengeRule == "Completed";
            int shownCount = trainingView ? s.ChallengeCompleted : s.ChallengeCount;
            challengeTitleText.Text = trainingView ? "千圈挑战 · 训练完整" : "千圈挑战 · 正式有效";
            challengeDigitsText.Text = $"{shownCount} / {s.ChallengeTarget}";
            double chW = ((FrameworkElement)challengeBarFill.Parent).ActualWidth;
            challengeBarFill.Width = chW * Math.Clamp((double)shownCount / Math.Max(1, s.ChallengeTarget), 0, 1);
            string entryText = !s.ChallengeArmed ? "普通练习" : s.ChallengeEntry switch
            {
                "Active" => "正式计圈中",
                "WrongCar" => "非GT3白名单",
                "WrongLayout" => "非GP布局",
                "WrongSource" => "需EVO直连",
                "Waiting" => "挑战待命",
                _ => "已开启"
            };
            string distText = imperial ? $"{s.TotalDistanceM / 1609.344:0.1} mi" : $"{s.TotalDistanceM / 1000.0:0.1} km";
            challengeSubText.Text = $"{entryText} · 正式 {s.ChallengeCount} · 完整 {s.ChallengeCompleted} · 总里程 {distText}";

            // Inputs & Aids
            SetBar(throttleFill, throttlePct, s.Throttle);
            SetBar(brakeFill, brakePct, s.Brake);
            SetBar(clutchFill, clutchPct, s.Clutch);

            double? steerVal = s.Steer;
            double? steerNorm = s.SteeringInput ?? (steerVal.HasValue ? Math.Clamp(steerVal.Value / 360.0, -1, 1) : null);
            steerDegText.Text = steerVal is { } sd ? $"{sd:+0;-0;0}°" : steerNorm is { } sn ? $"{sn * 100:+0;-0;0}%" : "N/A";
            double stHalf = Math.Max(0, ((FrameworkElement)steerNegFill.Parent).ActualWidth / 2.0);
            if (steerNorm is { } snv && double.IsFinite(snv))
            {
                double spx = Math.Clamp(Math.Abs(snv), 0, 1) * stHalf;
                steerNegFill.Width = snv < 0 ? spx : 0;
                steerPosFill.Width = snv > 0 ? spx : 0;
            }
            else { steerNegFill.Width = 0; steerPosFill.Width = 0; }

            bool tcOn = s.TcActive == true;
            tcLamp.Background = tcOn ? Palette.AmberTint : Palette.InputBg;
            tcLamp.BorderBrush = tcOn ? Palette.Amber : Palette.Line;
            tcLampText.Foreground = tcOn ? Palette.Amber : Palette.Mute;
            tcLampText.Text = tcOn ? "TC 介入" : "TC 待机";

            bool absOn = s.AbsActive == true;
            absLamp.Background = absOn ? Palette.RedTint : Palette.InputBg;
            absLamp.BorderBrush = absOn ? Palette.Red : Palette.Line;
            absLampText.Foreground = absOn ? Palette.Red : Palette.Mute;
            absLampText.Text = absOn ? "ABS 介入" : "ABS 待机";

            setupSummaryText.Text = $"TC {(s.Tc?.ToString() ?? "—")} · ABS {(s.Abs?.ToString() ?? "—")} · BB {(s.BrakeBias is { } bb ? $"{bb * 100:0.0}%" : "—")} · MAP {(s.EngineMap?.ToString() ?? "—")}";

            // Tyres, Brakes & Vehicle
            for (int i = 0; i < 4; i++)
            {
                var tc = s.TyreCore[i];
                wheelTempTexts[i].Text = tc is { } tv ? $"{tv:0.0}°C" : "N/A";
                if (tc is { } t)
                {
                    var color = t < 60 ? Palette.Blue : t <= 95 ? Palette.Green : Palette.Red;
                    wheelTempTexts[i].Foreground = color;
                    wheelCards[i].BorderBrush = t > 95 ? Palette.Red : Palette.Line;
                }
                else
                {
                    wheelTempTexts[i].Foreground = Palette.Mute;
                    wheelCards[i].BorderBrush = Palette.Line;
                }
                wheelPsiTexts[i].Text = s.Pressure[i] is { } p ? $"{p:0.0} PSI" : "PSI N/A";
                wheelBrakeTexts[i].Text = s.BrakeTemp[i] is { } b ? $"BRK {b:0}°C" : "BRK N/A";
            }
            string fuelStr = s.Fuel is { } fl ? $"{fl:0.1} L" + (s.FuelLaps is { } flp ? $" (~{flp:0.1}圈)" : "") : "N/A";
            string airStr = s.Air is { } ar ? $"{ar:0}°C" : "N/A";
            string roadStr = s.Road is { } rd ? $"{rd:0}°C" : "N/A";
            string coolStr = s.Coolant is { } cl ? $"{cl:0}°C" : "N/A";
            vehicleMetaText.Text = $"燃油 {fuelStr} · 气温 {airStr} / 路温 {roadStr} · 水温 {coolStr}";

            // Map & Curve
            mapStatusText.Text = s.RoutePoints.Length < 3 ? "等待首圈轨迹" : s.RouteComplete ? $"完整赛道 ({s.RoutePoints.Length} 点)" : $"实时绘制中 ({s.RoutePoints.Length} 点)";
            trackMap.Update(s.RoutePoints, s.RouteComplete, s.RouteOpen, s.PosX, s.PosZ);
            curveCanvas.Update(s.Trace, s.LastTraceSec, imperial);

            // Footer
            string hz = s.PollHz is { } ph ? $"{ph:0.0}/{s.UniqueHz ?? ph:0.0} Hz" : "N/A";
            string vram = s.VramGiB is { } vr && s.VramTotalGiB is { } vt ? $"{vr:0.1}/{vt:0.1} GB" : "N/A";
            string cpu = s.Cpu is { } cp ? $"{cp:0}%" : "N/A";
            string gpu = s.Gpu is { } gp ? $"{gp:0}%" : "N/A";
            footerText.Text = $"源 {s.Source ?? "—"}  |  采集 {hz}  |  队列 {s.QueueDepth}/{s.Capacity}  |  丢帧 {s.Dropped} · 撕裂 {s.Torn}  |  CPU {cpu} · GPU {gpu} · 独显 VRAM {vram}  |  服务内存 {(s.ProcessMiB is { } pm ? $"{pm:0} MB" : "N/A")}  |  原生 WPF（可绑核显零独显占用）";
        });
    }

    private void SetPhase(string text, Brush fg, Brush bg, Brush border)
    {
        phaseText.Text = text;
        phaseText.Foreground = fg;
        phaseDot.Fill = fg;
        phaseBadge.Background = bg;
        phaseBadge.BorderBrush = border;
    }

    private void SetValid(string text, Brush fg, Brush bg, Brush border)
    {
        validText.Text = text;
        validText.Foreground = fg;
        validBadge.Background = bg;
        validBadge.BorderBrush = border;
    }

    private static void SetBar(Border fill, TextBlock label, double? value)
    {
        if (value is { } v && double.IsFinite(v))
        {
            double c = Math.Clamp(v, 0, 1);
            double w = ((FrameworkElement)fill.Parent).ActualWidth;
            fill.Width = w * c;
            label.Text = $"{Math.Round(c * 100)}%";
        }
        else
        {
            fill.Width = 0;
            label.Text = "N/A";
        }
    }

    private static string FormatTime(double? ms)
    {
        if (ms is not { } v || !double.IsFinite(v) || v < 0) return "N/A";
        int total = (int)Math.Floor(v);
        int min = total / 60000;
        int sec = total / 1000 % 60;
        int rem = total % 1000;
        return $"{min}:{sec:D2}.{rem:D3}";
    }

    private static string FormatSplit(double? ms)
    {
        if (ms is not { } v || !double.IsFinite(v) || v <= 0) return "N/A";
        return v >= 60000 ? FormatTime(v) : (v / 1000.0).ToString("0.000", CultureInfo.InvariantCulture);
    }

    private static Grid MakeColumns(double c0, double c1, double c2, Thickness margin)
    {
        var g = new Grid { Margin = margin };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c0, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c2, GridUnitType.Star) });
        return g;
    }

    private static Border PanelCard(UIElement child) => new()
    {
        Background = Palette.Card,
        BorderBrush = Palette.Line,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14, 11, 14, 11),
        Child = child
    };

    private static Border Badge(UIElement child, Brush bg, Brush border) => new()
    {
        Background = bg,
        BorderBrush = border,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(5),
        Padding = new Thickness(9, 4, 9, 4),
        Margin = new Thickness(6, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Child = child
    };

    private static TextBlock CardHeading(string title, string sub)
    {
        var tb = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Palette.Ink, Margin = new Thickness(0, 0, 0, 8) };
        tb.Inlines.Add(new System.Windows.Documents.Run(title));
        tb.Inlines.Add(new System.Windows.Documents.Run("  " + sub) { FontFamily = Palette.Mono, FontSize = 10.5, Foreground = Palette.Mute, FontWeight = FontWeights.Normal });
        return tb;
    }

    private static TextBlock AddMetricRow(StackPanel parent, string label, Brush valueBrush)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = Palette.Mute, VerticalAlignment = VerticalAlignment.Center });
        var val = new TextBlock { Text = "N/A", FontFamily = Palette.Mono, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = valueBrush, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(val, 1);
        row.Children.Add(val);
        parent.Children.Add(row);
        return val;
    }

    private static (Border Fill, TextBlock Pct) AddInputBar(StackPanel parent, string label, Brush color)
    {
        var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        row.Children.Add(new TextBlock { Text = label, FontFamily = Palette.Mono, FontSize = 11.5, Foreground = Palette.Mute, VerticalAlignment = VerticalAlignment.Center });
        var track = new Border { Height = 12, Background = Palette.InputBg, BorderBrush = Palette.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), ClipToBounds = true };
        var fill = new Border { Background = color, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        track.Child = fill;
        Grid.SetColumn(track, 1);
        row.Children.Add(track);
        var pct = new TextBlock { Text = "N/A", FontFamily = Palette.Mono, FontSize = 12, Foreground = Palette.Ink, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(pct, 2);
        row.Children.Add(pct);
        parent.Children.Add(row);
        return (fill, pct);
    }

    private static TextBlock AddLegend(StackPanel parent, string label, Brush color)
    {
        parent.Children.Add(new Border { Width = 10, Height = 3, Background = color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0), CornerRadius = new CornerRadius(1) });
        var tb = new TextBlock { Text = label, FontSize = 11, Foreground = Palette.Mute, VerticalAlignment = VerticalAlignment.Center };
        parent.Children.Add(tb);
        return tb;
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
