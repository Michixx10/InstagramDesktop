using System.Runtime.InteropServices;
using InstagramDesktop.App.Controls;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Infrastructure.Settings;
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

public sealed class ThemeService(SettingsStore store, ThemeFiles files, WebSession session)
{
    // What WinUI's own controls take their accent from, in every theme.
    private static readonly string[] Accents =
    [
        "AccentButtonBackground", "AccentFillColorDefaultBrush", "AccentFillColorSecondaryBrush", "AccentFillColorTertiaryBrush",
        "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush", "AccentTextFillColorTertiaryBrush", "IgOwnBubbleBrush",
    ];

    private readonly Dictionary<bool, Dictionary<string, Color>> _usual = [];
    private Window? _window;
    private string? _font;

    /// <summary>The colours and shapes are different now.</summary>
    public event Action? Changed;

    /// <summary>The one of the app's own themes that is used, unless there is an <see cref="Own"/> one.</summary>
    public AppTheme Theme => store.Current.Theme;

    /// <summary>The theme of the user's own that is used, or null.</summary>
    public OwnTheme? Own { get; private set; }

    /// <summary>The path of the picture behind the pages, or null.</summary>
    public string? Wallpaper => files.PathOf(Own?.Wallpaper);

    /// <summary>The picture behind the pages of a theme, as see-through as the theme wants it, or null.</summary>
    /// <param name="width">How large it is shown at most.</param>
    public ImageBrush? WallpaperOf(OwnTheme theme, int width) => files.PathOf(theme.Wallpaper) is { } path
        ? new ImageBrush
        {
            ImageSource = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = width, UriSource = new Uri(path) },
            Opacity = theme.WallpaperStrength / 100.0,
            Stretch = Stretch.UniformToFill,
        }
        : null;

    private ThemeColors? Colors => Own?.Colors ?? ThemeColors.Of(Theme);

    public void Choose(AppTheme theme)
    {
        Own = null;
        store.Current = store.Current with { Theme = theme, ThemeFile = "" };
        _ = CrossfadeAsync();
    }

    public void Choose(OwnTheme theme)
    {
        Own = theme;
        store.Current = store.Current with { ThemeFile = theme.File };
        _ = CrossfadeAsync();
    }

    /// <summary>Shows a change to the user's own theme at once, while they are still at it.</summary>
    public void Update(OwnTheme theme)
    {
        Own = theme;
        Apply();
    }

    /// <summary>A theme for the user to change, which looks like the one they use now.</summary>
    public OwnTheme Copy(string name) => Own is { } own
        ? own with { File = "", Name = name }
        : OwnTheme.From(name, Colors ?? Usual((_window?.Content as FrameworkElement)?.ActualTheme == ElementTheme.Dark), Look.Shapes);

    public void Attach(Window window)
    {
        _window = window;
        Own = files.Read(store.Current.ThemeFile);
        Apply();
        ((FrameworkElement)window.Content).ActualThemeChanged += (_, _) => ColorTitleBar();
    }

    /// <summary>Whether a coloured band with the name lies at the top of the window, as in an old Instagram.</summary>
    public bool HasBand => Colors?.Bars?.Band is not null;

    /// <summary>Whether the buttons of the window stand on something dark.</summary>
    public bool HasDarkTop => Colors?.Bars is { Band: not null } bars ? bars.BandText == Rgb.White : (_window?.Content as FrameworkElement)?.ActualTheme == ElementTheme.Dark;

    // Windows can tint these with the accent colour, which may be unreadable on the app's background.
    private void ColorTitleBar()
    {
        var bar = _window!.AppWindow.TitleBar;
        bar.ButtonForegroundColor = HasDarkTop ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
        bar.ButtonInactiveForegroundColor = HasBand ? HasDarkTop ? Microsoft.UI.Colors.LightGray : Microsoft.UI.Colors.DimGray : Microsoft.UI.Colors.Gray;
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

        var colors = Colors;
        foreach (var isDark in new[] { false, true })
        {
            // The elements share these brushes, so they change with them.
            foreach (var (key, color) in colors?.IsDark == isDark ? Replace(colors) : UsualColors(isDark))
            {
                Paint(Brushes(isDark, key), color);
            }
        }

        bool? isAlwaysDark = colors?.IsDark ?? Theme switch
        {
            AppTheme.Light => false,
            AppTheme.Dark => true,
            _ => null,
        };
        Look.Change(Own ?? ThemeShapes.Of(Theme));
        if (_font != Look.Shapes.Font)
        {
            _font = Look.Shapes.Font;
            foreach (var set in new[] { "Light", "Dark" })
            {
                ((ResourceDictionary)Application.Current.Resources.MergedDictionaries[1].ThemeDictionaries[set])["ContentControlThemeFontFamily"] = Look.Font;
            }

            // Controls that are there already only look it up again when they change between light and dark.
            root.RequestedTheme = root.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
        }

        root.RequestedTheme = isAlwaysDark is { } dark ? dark ? ElementTheme.Dark : ElementTheme.Light : ElementTheme.Default;
        session.ColorScheme = isAlwaysDark is { } web ? web ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light : CoreWebView2PreferredColorScheme.Auto;
        _window.AppWindow.TitleBar.PreferredTheme = isAlwaysDark is null ? TitleBarTheme.UseDefaultAppMode : HasDarkTop ? TitleBarTheme.Dark : TitleBarTheme.Light;
        ColorTitleBar();
        Changed?.Invoke();
    }

    /// <summary>The colours of a theme by the names of their brushes. The one that follows Windows has those of the light one.</summary>
    public IReadOnlyDictionary<string, Color> ColorsOf(AppTheme theme) =>
        ThemeColors.Of(theme) is { } colors ? Replace(colors) : UsualColors(isDark: theme == AppTheme.Dark);

    public IReadOnlyDictionary<string, Color> ColorsOf(OwnTheme theme) => Replace(theme.Colors);

    /// <summary>The light or dark set the way a theme writes its colours.</summary>
    private ThemeColors Usual(bool isDark)
    {
        var all = UsualColors(isDark);
        uint Of(string key) => (uint)((all[key].R << 16) | (all[key].G << 8) | all[key].B);
        return new(
            isDark, Of("IgBackgroundBrush"), Of("IgCardBrush"), Of("IgTextBrush"), Of("IgSecondaryTextBrush"), Of("IgBorderBrush"),
            Of("IgHoverBrush"), Of("IgPressedBrush"), Of("AccentButtonBackground"), Of("AccentButtonForeground"));
    }

    private Dictionary<string, Color> Replace(ThemeColors colors)
    {
        var all = new Dictionary<string, Color>(UsualColors(colors.IsDark));
        void Set(uint color, params ReadOnlySpan<string> keys)
        {
            foreach (var key in keys)
            {
                // Some are see-through, and stay so.
                all[key] = Views.Show.Color(((uint)all[key].A << 24) | color);
            }
        }

        Set(colors.Background, "IgBackgroundBrush", "IgSidebarBrush", "IgSidebarBrush 2");
        Set(colors.Card, "IgCardBrush", "IgGlassBrush", "AcrylicInAppFillColorDefaultBrush", "SolidBackgroundFillColorBaseBrush");
        Set(colors.Text, "IgTextBrush", "IgNameBrush", "IgBandTextBrush", "IgSidebarTextBrush", "IgSidebarChosenTextBrush", "IgOtherBubbleTextBrush");
        Set(colors.SecondaryText, "IgSecondaryTextBrush");
        Set(colors.Border, "IgBorderBrush", "IgSidebarEdgeBrush");
        Set(colors.Hover, "IgHoverBrush", "IgSidebarChosenBrush");
        Set(colors.Pressed, "IgPressedBrush", "IgSidebarHoverBrush", "IgOtherBubbleBrush");
        Set(colors.Accent, Accents);
        Set(Rgb.Mix(colors.Accent, colors.Background, 0.12), "AccentButtonBackgroundPointerOver");
        Set(Rgb.Mix(colors.Accent, colors.Background, 0.25), "AccentButtonBackgroundPressed");
        Set(colors.AccentText, "AccentButtonForeground", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed", "TextOnAccentFillColorPrimaryBrush", "IgOwnBubbleTextBrush");
        if (colors.OwnBubble is { } own)
        {
            Set(own.Fill, "IgOwnBubbleBrush");
            Set(own.Text, "IgOwnBubbleTextBrush");
        }

        if (colors.OtherBubble is { } other)
        {
            Set(other.Fill, "IgOtherBubbleBrush");
            Set(other.Text, "IgOtherBubbleTextBrush");
        }

        if (colors.Bars is { } bars)
        {
            Set(bars.Name, "IgNameBrush");
            if (bars.Band is { } band)
            {
                all["IgBandBrush"] = Views.Show.Color(0xFF000000 | band);
                all["IgBandBrush 2"] = Views.Show.Color(0xFF000000 | bars.BandEnd);
                Set(bars.BandText, "IgBandTextBrush");
            }

            Set(bars.Side, "IgSidebarBrush");
            Set(bars.SideEnd, "IgSidebarBrush 2");
            Set(bars.SideText, "IgSidebarTextBrush");
            Set(bars.SideHover, "IgSidebarHoverBrush");
            Set(bars.SideChosen, "IgSidebarChosenBrush");
            Set(bars.SideChosenText, "IgSidebarChosenTextBrush");
            Set(bars.SideEdge, "IgSidebarEdgeBrush");
        }

        return all;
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
                "IgSidebarHoverBrush", "IgSidebarChosenBrush", "IgSidebarEdgeBrush", "IgOwnBubbleTextBrush", "IgOtherBubbleBrush", "IgOtherBubbleTextBrush",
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
