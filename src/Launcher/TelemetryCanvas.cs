using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Nagi.Launcher;

/// <summary>Zero-allocation direct DrawingContext live track map rendered natively by WPF.</summary>
internal sealed class TrackMapCanvas : FrameworkElement
{
    private static readonly Brush SurfaceBg = Freeze(0x0E, 0x14, 0x1D);
    private static readonly Pen RoadOuter = FreezePen(0x28, 0x35, 0x47, 9.0);
    private static readonly Pen RoadInner = FreezePen(0xCE, 0xDA, 0xE8, 3.2);
    private static readonly Pen StartLinePen = FreezePen(0xF9, 0xC3, 0x61, 2.5);
    private static readonly Brush CarGlow = FreezeAlpha(0x58, 0xEE, 0x47, 0x51);
    private static readonly Brush CarDot = Freeze(0xEE, 0x47, 0x51);
    private static readonly Pen CarStroke = FreezePen(0xFF, 0xFF, 0xFF, 1.8);
    private static readonly Typeface LabelFace = new(Palette.Sans, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private MapPoint[] points = [];
    private bool complete;
    private bool open;
    private double? carX;
    private double? carZ;

    public void Update(MapPoint[] routePoints, bool isComplete, bool isOpen, double? x, double? z)
    {
        points = routePoints;
        complete = isComplete;
        open = isOpen;
        carX = x;
        carZ = z;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10) return;

        dc.DrawRoundedRectangle(SurfaceBg, null, new Rect(0, 0, w, h), 6, 6);

        if (points.Length < 3)
        {
            var ft = new FormattedText("等待首圈完整轨迹生成实时赛道图", CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, LabelFace, 12, Palette.Mute, 1.0);
            dc.DrawText(ft, new Point((w - ft.Width) / 2, (h - ft.Height) / 2));
            return;
        }

        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
        double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            if (p.X < minX) minX = p.X;
            if (p.X > maxX) maxX = p.X;
            if (p.Z < minZ) minZ = p.Z;
            if (p.Z > maxZ) maxZ = p.Z;
        }

        double spanX = Math.Max(10, maxX - minX);
        double spanZ = Math.Max(10, maxZ - minZ);
        double pad = 18;
        double scale = Math.Min((w - pad * 2) / spanX, (h - pad * 2) / spanZ);
        double offX = (w - spanX * scale) / 2.0;
        double offY = (h - spanZ * scale) / 2.0;

        Point Map(double x, double z) => new((x - minX) * scale + offX, (z - minZ) * scale + offY);

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(Map(points[0].X, points[0].Z), false, complete && !open);
            for (int i = 1; i < points.Length; i++)
                ctx.LineTo(Map(points[i].X, points[i].Z), true, true);
        }
        geom.Freeze();

        dc.DrawGeometry(null, RoadOuter, geom);
        dc.DrawGeometry(null, RoadInner, geom);

        // Start/finish marker perpendicular tick
        var s0 = Map(points[0].X, points[0].Z);
        var s1 = Map(points[Math.Min(2, points.Length - 1)].X, points[Math.Min(2, points.Length - 1)].Z);
        double dx = s1.X - s0.X, dy = s1.Y - s0.Y;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len > 0.1)
        {
            double nx = -dy / len * 7.5, ny = dx / len * 7.5;
            dc.DrawLine(StartLinePen, new Point(s0.X - nx, s0.Y - ny), new Point(s0.X + nx, s0.Y + ny));
        }

        if (carX is { } cx && carZ is { } cz && double.IsFinite(cx) && double.IsFinite(cz))
        {
            var pt = Map(cx, cz);
            dc.DrawEllipse(CarGlow, null, pt, 10.5, 10.5);
            dc.DrawEllipse(CarDot, CarStroke, pt, 5.2, 5.2);
        }
    }

    private static SolidColorBrush Freeze(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
    private static SolidColorBrush FreezeAlpha(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
    private static Pen FreezePen(byte r, byte g, byte b, double w)
    {
        var p = new Pen(Freeze(r, g, b), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }
}

/// <summary>Native 15-second rolling telemetry chart with throttle, brake, speed and steering channels.</summary>
internal sealed class TelemetryCurveCanvas : FrameworkElement
{
    private static readonly Brush SurfaceBg = Freeze(0x0E, 0x14, 0x1D);
    private static readonly Pen GridPen = FreezePen(0x23, 0x2F, 0x3F, 1.0);
    private static readonly Pen ThrottlePen = FreezePen(0x4A, 0xDE, 0x94, 2.0);
    private static readonly Pen BrakePen = FreezePen(0xEE, 0x47, 0x51, 2.0);
    private static readonly Pen SpeedPen = FreezePen(0x5E, 0xB8, 0xFF, 1.8);
    private static readonly Pen SteerPen = FreezeDashedPen(0xF9, 0xC3, 0x61, 1.3);
    private static readonly Typeface MonoFace = new(Palette.Mono, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private TraceSample[] samples = [];
    private double latestSec;
    private bool imperial;

    public void Update(List<TraceSample> trace, double latest, bool useImperial = false)
    {
        samples = trace.Count == 0 ? [] : trace.ToArray();
        latestSec = latest;
        imperial = useImperial;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 40 || h < 40) return;

        dc.DrawRoundedRectangle(SurfaceBg, null, new Rect(0, 0, w, h), 6, 6);

        double left = 36, right = w - 42, top = 12, bottom = h - 18;
        double pw = Math.Max(10, right - left);
        double ph = Math.Max(10, bottom - top);

        // Horizontal percentage & speed grid (0%, 25%, 50%, 75%, 100% | 0..320 km/h or 0..200 mph)
        double maxSpeed = imperial ? 200.0 : 320.0;
        double speedFactor = imperial ? 0.62137119 : 1.0;
        for (int i = 0; i <= 4; i++)
        {
            double frac = i / 4.0;
            double y = bottom - frac * ph;
            dc.DrawLine(GridPen, new Point(left, y), new Point(right, y));
            var pctTxt = new FormattedText($"{(int)(frac * 100)}%", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, MonoFace, 10, Palette.Mute, 1.0);
            dc.DrawText(pctTxt, new Point(4, y - pctTxt.Height / 2));
            var spdTxt = new FormattedText($"{(int)(frac * maxSpeed)}", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, MonoFace, 10, Palette.Blue, 1.0);
            dc.DrawText(spdTxt, new Point(right + 6, y - spdTxt.Height / 2));
        }

        if (samples.Length < 2)
        {
            var waiting = new FormattedText("等待实时遥测采样…", CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, MonoFace, 11.5, Palette.Mute, 1.0);
            dc.DrawText(waiting, new Point(left + (pw - waiting.Width) / 2, top + (ph - waiting.Height) / 2));
            return;
        }

        const double windowSec = 15.0;
        double tEnd = latestSec;
        double tStart = tEnd - windowSec;

        double maxSteer = 90.0;
        for (int i = 0; i < samples.Length; i++)
            if (samples[i].Steer is { } st && Math.Abs(st) > maxSteer) maxSteer = Math.Abs(st);
        maxSteer = Math.Min(540.0, Math.Ceiling(maxSteer / 45.0) * 45.0);

        DrawSeries(dc, SteerPen, left, top, pw, ph, tStart, windowSec, s => s.Steer is { } st ? 0.5 + Math.Clamp(st / maxSteer, -1.0, 1.0) * 0.48 : null);
        DrawSeries(dc, SpeedPen, left, top, pw, ph, tStart, windowSec, s => s.Speed is { } v ? Math.Clamp((v * speedFactor) / maxSpeed, 0.0, 1.0) : null);
        DrawSeries(dc, BrakePen, left, top, pw, ph, tStart, windowSec, s => s.Brake is { } b ? Math.Clamp(b, 0.0, 1.0) : null);
        DrawSeries(dc, ThrottlePen, left, top, pw, ph, tStart, windowSec, s => s.Throttle is { } t ? Math.Clamp(t, 0.0, 1.0) : null);
    }

    private void DrawSeries(DrawingContext dc, Pen pen, double left, double top, double pw, double ph,
        double tStart, double windowSec, Func<TraceSample, double?> selector)
    {
        var geom = new StreamGeometry();
        bool started = false;
        using (var ctx = geom.Open())
        {
            double prevX = double.NaN;
            for (int i = 0; i < samples.Length; i++)
            {
                var s = samples[i];
                if (s.TimeSec < tStart) continue;
                var val = selector(s);
                if (val is not { } norm || !double.IsFinite(norm))
                {
                    started = false;
                    continue;
                }
                double x = left + ((s.TimeSec - tStart) / windowSec) * pw;
                double y = top + (1.0 - norm) * ph;
                if (!started || (double.IsFinite(prevX) && x - prevX > pw * 0.15))
                {
                    ctx.BeginFigure(new Point(x, y), false, false);
                    started = true;
                }
                else
                {
                    ctx.LineTo(new Point(x, y), true, true);
                }
                prevX = x;
            }
        }
        geom.Freeze();
        dc.DrawGeometry(null, pen, geom);
    }

    private static SolidColorBrush Freeze(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
    private static Pen FreezePen(byte r, byte g, byte b, double w)
    {
        var p = new Pen(Freeze(r, g, b), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }
    private static Pen FreezeDashedPen(byte r, byte g, byte b, double w)
    {
        var p = new Pen(Freeze(r, g, b), w)
        {
            DashStyle = new DashStyle([4, 3], 0),
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        p.Freeze();
        return p;
    }
}
