using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Shows the wordmark in the open sidebar and a small tile in the icon-only one.</summary>
public sealed partial class SidebarLogo : UserControl
{
    private const double WordmarkMinWidth = 180;
    private bool _isCompact;

    public SidebarLogo() => InitializeComponent();

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var isCompact = e.NewSize.Width < WordmarkMinWidth;
        if (isCompact != _isCompact)
        {
            _isCompact = isCompact;
            Motion.FadeTo(Wordmark, isCompact ? 0 : 1);
            Motion.FadeTo(Tile, isCompact ? 1 : 0);
        }
    }
}
