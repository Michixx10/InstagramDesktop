using System.Runtime.InteropServices;
using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Windows.UI;

namespace InstagramDesktop.App.Services;

public sealed class ThemeService(SettingsStore store, WebSession session)
{
    // What WinUI's own controls take their accent from, in every theme.
    private static readonly string[] Accents =
    [
        "AccentButtonBackground", "AccentFillColorDefaultBrush", "AccentFillColorSecondaryBrush", "AccentFillColorTertiaryBrush",
        "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush", "AccentTextFillColorTertiaryBrush", "IgOwnBubbleBrush",
    ];

    private readonly Dictionary<bool, Dictionary<string, Color>> _usual = [];
    private Window? _window;

    /// <summary>The colours are different now.</summary>
    public event Action? Changed;

    public AppTheme Theme
    {
        get => store.Current.Theme;
        set
        {
            store.Current = store.Current with { Theme = value };
            _ = CrossfadeAsync();
        }
    }

    public void Attach(Window window)
    {
        _window = window;
        Apply();
        ((FrameworkElement)window.Content).ActualThemeChanged += (_, _) => ColorTitleBar();
    }

    /// <summary>Whether the app looks like an Instagram of the past.</summary>
    public bool IsRetro => ThemeColors.Of(Theme)?.Retro is not null;

    /// <summary>Whether the buttons of the window stand on something dark.</summary>
    public bool HasDarkTop => IsRetro || (_window?.Content as FrameworkElement)?.ActualTheme == ElementTheme.Dark;

    // Windows can tint these with the accent colour, which may be unreadable on the app's background.
    private void ColorTitleBar()
    {
        var bar = _window!.AppWindow.TitleBar;
        bar.ButtonForegroundColor = HasDarkTop ? Colors.White : Colors.Black;
        bar.ButtonInactiveForegroundColor = IsRetro ? Colors.LightGray : Colors.Gray;
    }

    /// <summary>Fades a picture of the old theme out over the new one.</summary>
    private async Task CrossfadeAsync()
    {
        if (_window?.Content is not Panel root)
        {
            return;
        }

        var picture = new RenderTargetBitmap();
        try
        {
            await picture.RenderAsync(root);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            // A minimised window cannot be captured, and nobody would see the fade.
            Apply();
            return;
        }

        var overlay = new Image { Source = picture, Stretch = Stretch.Fill, IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(overlay, AccessibilityView.Raw);
        root.Children.Add(overlay);
        Apply();
        Motion.FadeOut(overlay, () => root.Children.Remove(overlay));
    }

    private void Apply()
    {
        if (_window?.Content is not FrameworkElement root)
        {
            return;
        }

        var colors = ThemeColors.Of(Theme);
        foreach (var isDark in new[] { false, true })
        {
            // The elements share these brushes, so they change with them.
            foreach (var (key, color) in colors?.IsDark == isDark ? Replace(colors) : UsualColors(isDark))
            {
                Paint(Brushes(isDark, key), color);
            }
        }

        bool? isAlwaysDark = Theme switch
        {
            AppTheme.System => null,
            AppTheme.Light => false,
            AppTheme.Dark => true,
            _ => colors!.IsDark,
        };
        root.RequestedTheme = isAlwaysDark is { } dark ? dark ? ElementTheme.Dark : ElementTheme.Light : ElementTheme.Default;
        session.ColorScheme = isAlwaysDark is { } web ? web ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light : CoreWebView2PreferredColorScheme.Auto;
        _window.AppWindow.TitleBar.PreferredTheme = isAlwaysDark is null ? TitleBarTheme.UseDefaultAppMode : HasDarkTop ? TitleBarTheme.Dark : TitleBarTheme.Light;
        ColorTitleBar();
        Changed?.Invoke();
    }

    /// <summary>The colours of a theme by the names of their brushes. The one that follows Windows has those of the light one.</summary>
    public IReadOnlyDictionary<string, Color> ColorsOf(AppTheme theme) =>
        ThemeColors.Of(theme) is { } colors ? Replace(colors) : UsualColors(isDark: theme == AppTheme.Dark);

    private Dictionary<string, Color> Replace(ThemeColors colors)
    {
        var all = new Dictionary<string, Color>(UsualColors(colors.IsDark));
        void Set(uint color, params ReadOnlySpan<string> keys)
        {
            foreach (var key in keys)
            {
                // Some are see-through, and stay so.
                all[key] = Show.Color(((uint)all[key].A << 24) | color);
            }
        }

        Set(colors.Background, "IgBackgroundBrush", "IgSidebarBrush", "IgSidebarBrush 2");
        Set(colors.Card, "IgCardBrush", "IgGlassBrush", "AcrylicInAppFillColorDefaultBrush", "SolidBackgroundFillColorBaseBrush");
        Set(colors.Text, "IgTextBrush", "IgNameBrush", "IgBandTextBrush", "IgSidebarTextBrush", "IgSidebarChosenTextBrush");
        Set(colors.SecondaryText, "IgSecondaryTextBrush");
        Set(colors.Border, "IgBorderBrush", "IgSidebarEdgeBrush");
        Set(colors.Hover, "IgHoverBrush", "IgSidebarChosenBrush");
        Set(colors.Pressed, "IgPressedBrush", "IgSidebarHoverBrush");
        Set(colors.Accent, Accents);
        Set(Mix(colors.Accent, colors.Background, 0.12), "AccentButtonBackgroundPointerOver");
        Set(Mix(colors.Accent, colors.Background, 0.25), "AccentButtonBackgroundPressed");
        Set(colors.AccentText, "AccentButtonForeground", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed", "TextOnAccentFillColorPrimaryBrush", "IgOwnBubbleTextBrush");
        if (colors.Retro is { } old)
        {
            Set(old.Name, "IgNameBrush");
            all["IgBandBrush"] = Show.Color(0xFF000000 | old.Band);
            all["IgBandBrush 2"] = Show.Color(0xFF000000 | old.BandEnd);
            Set(0xFFFFFF, "IgBandTextBrush", "IgSidebarChosenTextBrush");
            Set(old.Side, "IgSidebarBrush");
            Set(old.SideEnd, "IgSidebarBrush 2");
            Set(old.SideText, "IgSidebarTextBrush");
            Set(old.SideHover, "IgSidebarHoverBrush");
            Set(old.SideChosen, "IgSidebarChosenBrush");
            Set(old.SideEdge, "IgSidebarEdgeBrush");
        }

        return all;
    }

    private static uint Mix(uint color, uint other, double part)
    {
        uint Channel(int shift) => (uint)Math.Round((((color >> shift) & 0xFF) * (1 - part)) + (((other >> shift) & 0xFF) * part)) << shift;
        return Channel(16) | Channel(8) | Channel(0);
    }

    /// <summary>What Theme.xaml and WinUI say, before a theme changes it.</summary>
    private Dictionary<string, Color> UsualColors(bool isDark)
    {
        if (!_usual.TryGetValue(isDark, out var usual))
        {
            _usual[isDark] = usual = [];
            foreach (var key in (string[])[
                "IgBackgroundBrush", "IgCardBrush", "IgGlassBrush", "IgTextBrush", "IgSecondaryTextBrush", "IgBorderBrush", "IgHoverBrush", "IgPressedBrush", "IgNameBrush",
                "IgBandBrush", "IgBandBrush 2", "IgBandTextBrush", "IgSidebarBrush", "IgSidebarBrush 2", "IgSidebarTextBrush", "IgSidebarChosenTextBrush",
                "IgSidebarHoverBrush", "IgSidebarChosenBrush", "IgSidebarEdgeBrush", "IgOwnBubbleTextBrush",
                .. Accents, "AccentButtonBackgroundPointerOver", "AccentButtonBackgroundPressed",
                "AccentButtonForeground", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed", "TextOnAccentFillColorPrimaryBrush",
                "AcrylicInAppFillColorDefaultBrush", "SolidBackgroundFillColorBaseBrush"])
            {
                usual[key] = Brushes(isDark, key) switch
                {
                    SolidColorBrush brush => brush.Color,
                    AcrylicBrush brush => brush.TintColor,
                    var stop => ((GradientStop)stop).Color,
                };
            }
        }

        return usual;
    }

    /// <summary>A brush of the light or dark set, or for "name 2" the second colour of a gradient.</summary>
    private static DependencyObject Brushes(bool isDark, string key)
    {
        var sets = Application.Current.Resources.MergedDictionaries;
        var name = key.Split(' ')[0];

        // The app's own set comes last and goes first.
        var brush = (((ResourceDictionary)sets[1].ThemeDictionaries[isDark ? "Dark" : "Light"]).TryGetValue(name, out var own)
            ? own
            : ((ResourceDictionary)sets[0].ThemeDictionaries[isDark ? "Default" : "Light"])[name]) as DependencyObject;
        return brush is LinearGradientBrush gradient ? gradient.GradientStops[name == key ? 0 : 1] : brush!;
    }

    private static void Paint(DependencyObject brush, Color color)
    {
        switch (brush)
        {
            case SolidColorBrush solid:
                solid.Color = color;
                break;
            case AcrylicBrush glass:
                glass.TintColor = color;
                glass.FallbackColor = Color.FromArgb(glass.FallbackColor.A, color.R, color.G, color.B);
                break;
            case GradientStop stop:
                stop.Color = color;
                break;
        }
    }
}
