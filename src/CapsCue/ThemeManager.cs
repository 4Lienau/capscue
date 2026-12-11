using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace CapsCue;

/// <summary>
/// Owns the light and dark palettes. Apply writes one frozen brush per token into the
/// application resources (XAML reads them through DynamicResource, so a switch is live)
/// and keeps its own copy for the controls that draw in OnRender.
/// </summary>
public static class ThemeManager
{
    // The single source of truth: token name, light color, dark color.
    private static readonly (string Key, string Light, string Dark)[] Palette =
    {
        ("WindowBrush", "#FFFFFF", "#1C1C1E"),
        ("CellBrush", "#F6F6F6", "#2C2C2E"),
        ("HeaderCellBrush", "#EBEBEB", "#3A3A3C"),
        ("PillBrush", "#EFEFEF", "#3A3A3C"),
        ("PillHoverBrush", "#E6E6E6", "#48484A"),
        ("TabBarBrush", "#F0F0F0", "#2C2C2E"),
        ("TabSelectedBrush", "#DCDCDC", "#545458"),
        ("FieldBrush", "#E9E9E9", "#3A3A3C"),
        ("FieldHoverBrush", "#E2E2E2", "#48484A"),
        ("HoverBrush", "#EDEDED", "#3A3A3C"),
        ("PopupBrush", "#FFFFFF", "#2C2C2E"),
        ("PopupBorderBrush", "#E2E2E2", "#48484A"),
        ("DividerBrush", "#E5E5E5", "#3A3A3C"),
        ("MenuSeparatorBrush", "#E8E8E8", "#3A3A3C"),
        ("SeparatorBrush", "#D4D4D4", "#545458"),
        ("FieldSeparatorBrush", "#CFCFCF", "#545458"),
        ("SegmentSeparatorBrush", "#C8C8C8", "#545458"),
        ("PlaceholderBrush", "#D0D0D0", "#545458"),
        ("EdgeBrush", "#C2C2C2", "#6E6E73"),
        ("SwitchOffBrush", "#D1D1D6", "#545458"),
        ("AccentBrush", "#2F7BF6", "#4A90FF"),
        ("AccentSoftBrush", "#E3ECFD", "#1E3A66"),
        ("InkBrush", "#1D1D1F", "#F5F5F7"),
        ("SecondaryTextBrush", "#6E6E73", "#A1A1A6"),
        ("DisabledTextBrush", "#A8A8AD", "#636366"),
        ("DangerSoftBrush", "#FDE3E3", "#5C2B2B"),
        ("ErrorTextBrush", "#C0392B", "#FF6B5E"),
        ("PressedOverlayBrush", "#14000000", "#14FFFFFF"),
        ("HoverOverlayBrush", "#08000000", "#12FFFFFF"),
        ("ScrollThumbBrush", "#C4C4C4", "#636366"),
        ("ScrollThumbHoverBrush", "#A6A6A6", "#8E8E93"),
        ("NeutralBadgeBrush", "#1D1D1F", "#545458"),
        ("KnobCapTopBrush", "#FFFFFF", "#636366"),
        ("KnobCapBottomBrush", "#E6E6E6", "#48484A"),
        ("KnobTickBrush", "#48484A", "#AEAEB2"),
        ("SliderTrackBrush", "#DADADA", "#48484A"),
        ("SliderDotBrush", "#B0B0B0", "#6E6E73"),
        ("SliderThumbBrush", "#FFFFFF", "#D1D1D6"),
        ("SliderThumbEdgeBrush", "#C8C8C8", "#8E8E93"),
    };

    private static readonly Dictionary<string, Brush> Brushes = Build(AppTheme.Light);

    /// <summary>The theme most recently applied; Light until Apply is first called.</summary>
    public static AppTheme Current { get; private set; } = AppTheme.Light;

    /// <summary>Raised after Apply has replaced every brush.</summary>
    public static event Action? Changed;

    /// <summary>The theme Windows is set to for apps; Light when it cannot be read.</summary>
    public static AppTheme FromWindows()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0
                ? AppTheme.Dark
                : AppTheme.Light;
        }
        catch
        {
            return AppTheme.Light;
        }
    }

    /// <summary>Switch every palette brush to the given theme, then raise Changed.</summary>
    public static void Apply(AppTheme theme)
    {
        var next = Build(theme);
        foreach (var pair in next) Brushes[pair.Key] = pair.Value;
        Current = theme;

        var resources = System.Windows.Application.Current?.Resources;
        if (resources != null)
            foreach (var pair in next) resources[pair.Key] = pair.Value;

        Changed?.Invoke();
    }

    /// <summary>The current brush for a palette token, for controls that draw in OnRender.</summary>
    public static Brush Brush(string key) => Brushes[key];

    /// <summary>Make the native title bar of a window match the current theme. Failures are ignored.</summary>
    public static void ApplyTitleBar(System.Windows.Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;

        int dark = Current == AppTheme.Dark ? 1 : 0;
        try
        {
            if (DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int)) != 0)
                DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
        }
        catch
        {
            // An older Windows without the attribute keeps its default title bar.
        }
    }

    private static Dictionary<string, Brush> Build(AppTheme theme)
    {
        var result = new Dictionary<string, Brush>(Palette.Length);
        foreach (var (key, light, dark) in Palette)
        {
            var brush = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(theme == AppTheme.Dark ? dark : light));
            brush.Freeze();
            result[key] = brush;
        }
        return result;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
