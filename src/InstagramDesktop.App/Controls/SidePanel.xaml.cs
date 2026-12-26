using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace InstagramDesktop.App.Controls;

/// <summary>Slides in at the right side of a page, with comments or a list of people. It covers the page, or stands next to it if there is room.</summary>
public sealed partial class SidePanel : UserControl
{
    public const double Wide = 420;

    private Control? _opener;

    public SidePanel() => InitializeComponent();

    public bool IsOpen { get; private set; }

    /// <summary>What it shows, or null while it is closed.</summary>
    public object? Current => IsOpen ? Body.Content : null;

    /// <summary>Stands next to the page, which stays usable.</summary>
    public bool IsDocked
    {
        get;
        set
        {
            field = value;
            Shade.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            Rest.Width = new GridLength(value ? 0 : 1, GridUnitType.Star);
            TabFocusNavigation = value ? KeyboardNavigationMode.Local : KeyboardNavigationMode.Cycle;
        }
    }

    public event Action? OpenChanged;

    public void Open(string title, FrameworkElement body, bool takeFocus = true)
    {
        // If it is still closing, it turns around where it is.
        var wasClosed = Visibility == Visibility.Collapsed;
        _opener = IsOpen ? _opener : FocusManager.GetFocusedElement(XamlRoot) as Control;
        Title.Text = title;
        AutomationProperties.SetName(Sheet, title);
        AutomationProperties.SetName(CloseButton, $"Close {title.ToLowerInvariant()}");
        Body.Content = body;
        IsOpen = true;
        Visibility = Visibility.Visible;
        IsHitTestVisible = true;
        Motion.FadeTo(Shade, 1);
        Motion.SlideTo(Sheet, 0, from: wasClosed ? (float)Math.Min(ActualWidth > 0 ? ActualWidth : Wide, Wide) : null);
        if (takeFocus)
        {
            CloseButton.Focus(FocusState.Programmatic);
        }

        OpenChanged?.Invoke();
    }

    /// <summary>Returns false if it was closed already.</summary>
    public bool Close()
    {
        if (!IsOpen)
        {
            return false;
        }

        IsOpen = false;
        IsHitTestVisible = false;
        _opener?.Focus(FocusState.Programmatic);
        Motion.SlideTo(Sheet, (float)Sheet.ActualWidth);
        Motion.FadeOut(
            Shade,
            () =>
            {
                // It may be open again.
                if (!IsOpen)
                {
                    Visibility = Visibility.Collapsed;
                    Body.Content = null;
                }
            },
            milliseconds: 250);
        OpenChanged?.Invoke();
        return true;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnShadeTapped(object sender, TappedRoutedEventArgs e) => Close();
}
