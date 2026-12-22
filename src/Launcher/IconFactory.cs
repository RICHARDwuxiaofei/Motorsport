using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Nagi.Launcher;

internal static class IconFactory
{
    public static BitmapSource RenderLogo(int size)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            double r = size * 0.18;
            var bg = new LinearGradientBrush(
                Color.FromRgb(0x18, 0x20, 0x2B),
                Color.FromRgb(0x0D, 0x11, 0x17),
                new Point(0, 0), new Point(1, 1));
            var borderPen = new Pen(new SolidColorBrush(Color.FromRgb(0x36, 0x44, 0x57)), Math.Max(1, size * 0.03));
            double inset = borderPen.Thickness / 2.0;
            dc.DrawRoundedRectangle(bg, borderPen, new Rect(inset, inset, size - borderPen.Thickness, size - borderPen.Thickness), r, r);

            // Nagi Motorsport red emblem scaled from the web SVG viewBox (54 x 32).
            double scale = size * 0.74 / 54.0;
            double ox = (size - 54.0 * scale) / 2.0;
            double oy = (size - 32.0 * scale) / 2.0;
            var red = new SolidColorBrush(Color.FromRgb(0xF2, 0x48, 0x51));
            var accent = new SolidColorBrush(Color.FromRgb(0xFF, 0x70, 0x78));

            dc.PushTransform(new TranslateTransform(ox, oy));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.DrawGeometry(red, null, Geometry.Parse("M0,30 L10,2 L21,2 L30,18 L36,2 L48,2 L38,30 L27,30 L18,14 L12,30 Z"));
            dc.DrawGeometry(accent, null, Geometry.Parse("M41,30 L51,2 L54,2 L44,30 Z"));
            dc.Pop();
            dc.Pop();
        }

        var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }

    public static void WriteIcoFile(string path)
    {
        int[] sizes = [16, 32, 48, 256];
        var frames = new List<(int Size, byte[] Png)>(sizes.Length);
        foreach (int size in sizes)
        {
            var bmp = RenderLogo(size);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            frames.Add((size, ms.ToArray()));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var bw = new BinaryWriter(fs);
        bw.Write((ushort)0); // reserved
        bw.Write((ushort)1); // ICO type
        bw.Write((ushort)frames.Count);

        int offset = 6 + frames.Count * 16;
        foreach (var (size, png) in frames)
        {
            bw.Write((byte)(size >= 256 ? 0 : size));
            bw.Write((byte)(size >= 256 ? 0 : size));
            bw.Write((byte)0); // palette
            bw.Write((byte)0); // reserved
            bw.Write((ushort)1); // planes
            bw.Write((ushort)32); // bpp
            bw.Write(png.Length);
            bw.Write(offset);
            offset += png.Length;
        }
        foreach (var (_, png) in frames)
            bw.Write(png);
    }
}
