using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;

namespace InstagramDesktop.App.Controls;

/// <summary>
/// Lets the user look closer at what is in it, with two fingers on a touchpad or with Ctrl and the wheel. Nothing in it lays itself out anew,
/// unlike with <see cref="Zoomed"/>. While it is close, two fingers move it.
/// </summary>
public sealed partial class Lens : Grid
{
    // Two fingers that scroll are never quite the same distance apart.
    private const float ByAccident = 1.08f;

    private readonly ScrollViewer _scroller = new() { Style = (Style)Application.Current.Resources["LensStyle"] };
    private readonly FrameworkElement _page;

    public Lens(FrameworkElement page)
    {
        _scroller.Content = _page = page;
        _scroller.ViewChanged += (_, e) =>
        {
            if (!e.IsIntermediate && _scroller.ZoomFactor is > 1 and < ByAccident)
            {
                Reset();
            }
        };
        Children.Add(_scroller);
    }

    /// <summary>
    /// Whether the wheel is meant for this. What has a use of its own for the wheel has to ask, and needs a ManipulationMode without System.
    /// Otherwise Windows gives two fingers on a touchpad only to this, and never as a wheel.
    /// </summary>
    public bool Takes(PointerRoutedEventArgs wheel) => _scroller.ZoomFactor > 1 || wheel.KeyModifiers.HasFlag(VirtualKeyModifiers.Control);

    /// <summary>Shows everything again.</summary>
    public void Reset() => _scroller.ChangeView(0, 0, 1);

    protected override Size MeasureOverride(Size availableSize)
    {
        // Something that scrolls gives endless space to what is in it, and not every page can be measured with that.
        (_page.Width, _page.Height) = (availableSize.Width, availableSize.Height);
        return base.MeasureOverride(availableSize);
    }
}
