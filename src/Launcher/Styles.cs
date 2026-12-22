using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

namespace Nagi.Launcher;

internal static class Palette
{
    public static readonly SolidColorBrush Bg = Freeze(0x0D, 0x11, 0x17);
    public static readonly SolidColorBrush TopBar = Freeze(0x12, 0x18, 0x21);
    public static readonly SolidColorBrush Card = Freeze(0x16, 0x1D, 0x27);
    public static readonly SolidColorBrush InputBg = Freeze(0x10, 0x16, 0x1F);
    public static readonly SolidColorBrush Raised = Freeze(0x21, 0x2B, 0x38);
    public static readonly SolidColorBrush RaisedHover = Freeze(0x2D, 0x3A, 0x4C);
    public static readonly SolidColorBrush Line = Freeze(0x2F, 0x3B, 0x4B);
    public static readonly SolidColorBrush LineStrong = Freeze(0x49, 0x5B, 0x73);
    public static readonly SolidColorBrush Ink = Freeze(0xF1, 0xF5, 0xF9);
    public static readonly SolidColorBrush Mute = Freeze(0x98, 0xA8, 0xBC);
    public static readonly SolidColorBrush Red = Freeze(0xEE, 0x47, 0x51);
    public static readonly SolidColorBrush RedDark = Freeze(0xD9, 0x34, 0x40);
    public static readonly SolidColorBrush RedHover = Freeze(0xF2, 0x51, 0x5B);
    public static readonly SolidColorBrush RedTint = Freeze(0x2B, 0x1A, 0x1F);
    public static readonly SolidColorBrush Green = Freeze(0x4A, 0xDE, 0x94);
    public static readonly SolidColorBrush GreenTint = Freeze(0x14, 0x2B, 0x21);
    public static readonly SolidColorBrush GreenLine = Freeze(0x28, 0x5D, 0x42);
    public static readonly SolidColorBrush Amber = Freeze(0xF9, 0xC3, 0x61);
    public static readonly SolidColorBrush AmberTint = Freeze(0x2D, 0x25, 0x17);
    public static readonly SolidColorBrush AmberLine = Freeze(0x6D, 0x54, 0x2B);
    public static readonly SolidColorBrush Blue = Freeze(0x78, 0xB8, 0xFF);
    public static readonly SolidColorBrush BlueTint = Freeze(0x17, 0x27, 0x3A);
    public static readonly SolidColorBrush BlueLine = Freeze(0x36, 0x58, 0x80);

    public static readonly FontFamily Sans = new("Segoe UI, Microsoft YaHei UI, Microsoft YaHei");
    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas, JetBrains Mono");

    private static SolidColorBrush Freeze(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public static void EnableDarkTitleBar(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            int enabled = 1;
            if (DwmSetWindowAttribute(hwnd, 20, ref enabled, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, 19, ref enabled, sizeof(int));
        };
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static ResourceDictionary BuildTheme()
    {
        var dict = new ResourceDictionary();

        dict[typeof(Button)] = CreateButtonStyle(Raised, RaisedHover, LineStrong, Ink);
        dict["PrimaryButton"] = CreateButtonStyle(RedDark, RedHover, Red, Brushes.White);
        dict["DangerButton"] = CreateButtonStyle(RedTint, Freeze(0x42, 0x22, 0x29), Freeze(0x7F, 0x35, 0x3E), Freeze(0xFF, 0xA6, 0xAD));
        dict[typeof(TextBox)] = CreateTextBoxStyle();
        dict[typeof(CheckBox)] = CreateCheckBoxStyle();
        dict[typeof(ComboBox)] = CreateComboBoxStyle();
        return dict;
    }

    private static Style CreateButtonStyle(Brush normal, Brush hover, Brush border, Brush fg)
    {
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Control.BackgroundProperty, normal));
        style.Setters.Add(new Setter(Control.ForegroundProperty, fg));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, border));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 7, 12, 7)));
        style.Setters.Add(new Setter(Control.FontFamilyProperty, Sans));
        style.Setters.Add(new Setter(Control.FontSizeProperty, 13.0));
        style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
        style.Setters.Add(new Setter(FrameworkElement.CursorProperty, System.Windows.Input.Cursors.Hand));

        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;

        var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hover, "bd"));
        tpl.Triggers.Add(hoverTrigger);

        var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42));
        tpl.Triggers.Add(disabledTrigger);

        style.Setters.Add(new Setter(Control.TemplateProperty, tpl));
        return style;
    }

    private static Style CreateTextBoxStyle()
    {
        var style = new Style(typeof(TextBox));
        style.Setters.Add(new Setter(Control.BackgroundProperty, InputBg));
        style.Setters.Add(new Setter(Control.ForegroundProperty, Ink));
        style.Setters.Add(new Setter(TextBoxBase.CaretBrushProperty, Ink));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, Line));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 6, 8, 6)));
        style.Setters.Add(new Setter(Control.FontFamilyProperty, Mono));
        style.Setters.Add(new Setter(Control.FontSizeProperty, 12.5));
        style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
        return style;
    }

    private static Style CreateCheckBoxStyle()
    {
        var style = new Style(typeof(CheckBox));
        style.Setters.Add(new Setter(Control.ForegroundProperty, Ink));
        style.Setters.Add(new Setter(Control.FontFamilyProperty, Sans));
        style.Setters.Add(new Setter(Control.FontSizeProperty, 13.0));
        style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
        style.Setters.Add(new Setter(FrameworkElement.CursorProperty, System.Windows.Input.Cursors.Hand));
        return style;
    }

    private static Style CreateComboBoxStyle()
    {
        var style = new Style(typeof(ComboBox));
        style.Setters.Add(new Setter(Control.ForegroundProperty, Ink));
        style.Setters.Add(new Setter(Control.BackgroundProperty, InputBg));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, Line));
        style.Setters.Add(new Setter(Control.FontFamilyProperty, Sans));
        style.Setters.Add(new Setter(Control.FontSizeProperty, 13.0));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
        return style;
    }

    public static Border CardBox(UIElement child, Thickness? margin = null) => new()
    {
        Background = Card,
        BorderBrush = Line,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14),
        Margin = margin ?? new Thickness(0, 0, 0, 12),
        Child = child
    };

    public static TextBlock SectionTitle(string text, string? sub = null)
    {
        var tb = new TextBlock
        {
            FontFamily = Sans,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            Margin = new Thickness(0, 0, 0, 10)
        };
        tb.Inlines.Add(new System.Windows.Documents.Run(text));
        if (!string.IsNullOrEmpty(sub))
        {
            tb.Inlines.Add(new System.Windows.Documents.Run("  " + sub)
            {
                Foreground = Mute,
                FontSize = 11.5,
                FontWeight = FontWeights.Normal
            });
        }
        return tb;
    }
}
