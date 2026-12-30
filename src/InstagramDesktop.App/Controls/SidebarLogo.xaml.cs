using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Shows the wordmark in the open sidebar and a small tile in the strip of icons.</summary>
public sealed partial class SidebarLogo : UserControl
{
    private readonly ThemeService _themes = App.Services.GetRequiredService<ThemeService>();
    private bool _isWide;

    public SidebarLogo()
    {
        InitializeComponent();
        Look.Follow(this, static logo => logo.Wordmark.FontFamily = logo.Letters.FontFamily = Look.LogoFont);
        _themes.Changed += Update;
    }

    public void SetWide(bool isWide)
    {
        _isWide = isWide;
        Update();
    }

    private void Update()
    {
        // The old Instagram themes have the name at the top of the window already.
        var hasWordmark = _isWide && !_themes.HasBand;
        Camera.Visibility = Show.When(_themes.HasBand);
        Motion.FadeTo(Wordmark, hasWordmark ? 1 : 0);
        Motion.FadeTo(Tile, hasWordmark ? 0 : 1);
    }
}
