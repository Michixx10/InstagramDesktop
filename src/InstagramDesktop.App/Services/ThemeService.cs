using System.Runtime.InteropServices;
using InstagramDesktop.App.Controls;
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

namespace InstagramDesktop.App.Services;

public sealed class ThemeService(SettingsStore store, WebSession session)
{
    private Window? _window;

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
        var root = (FrameworkElement)window.Content;
        root.ActualThemeChanged += (_, _) => ColorTitleBar();
        ColorTitleBar();

        // Windows can tint these with the accent colour, which may be unreadable on the app's background.
        void ColorTitleBar()
        {
            var bar = window.AppWindow.TitleBar;
            bar.ButtonForegroundColor = root.ActualTheme == ElementTheme.Dark ? Colors.White : Colors.Black;
            bar.ButtonInactiveForegroundColor = Colors.Gray;
        }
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

        (root.RequestedTheme, _window.AppWindow.TitleBar.PreferredTheme, session.ColorScheme) = Theme switch
        {
            AppTheme.Light => (ElementTheme.Light, TitleBarTheme.Light, CoreWebView2PreferredColorScheme.Light),
            AppTheme.Dark => (ElementTheme.Dark, TitleBarTheme.Dark, CoreWebView2PreferredColorScheme.Dark),
            _ => (ElementTheme.Default, TitleBarTheme.UseDefaultAppMode, CoreWebView2PreferredColorScheme.Auto),
        };
    }
}
