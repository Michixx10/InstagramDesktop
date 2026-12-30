using System.Numerics;
using InstagramDesktop.App.Views;
using Microsoft.UI.Composition;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace InstagramDesktop.App.Controls;

/// <summary>
/// The app's tabs: a strip of icons that opens above the page while the mouse or the keyboard is on it.
/// It is always laid out in full and only cut off, so nothing inside moves when it opens. One highlight glides from tab to tab.
/// </summary>
public sealed partial class Sidebar : NavigationView
{
    // As far from the edges of the strip as from the tabs next to it.
    private const double Inset = 12;

    private readonly DispatcherTimer _opening = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly DispatcherTimer _closing = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _leaving = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly TranslateTransform _cut = new();
    private readonly TranslateTransform _edge = new();
    private readonly Border _hover = CreateHighlight("TabHoverStyle");
    private readonly Border _chosen = CreateHighlight("TabChosenStyle");
    private RectangleClip _hoverShape = null!;
    private RectangleClip _chosenShape = null!;
    private RectangleGeometry _shape = null!;
    private RectangleGeometry _usualShape = null!;
    private Grid? _pane;
    private Grid _tabs = null!;
    private SidebarLogo? _logo;
    private bool _isOver;
    private bool _hasKeys;
    private bool _isHovering;
    private Vector3 _chosenPlace;

    public Sidebar()
    {
        Loaded += OnLoaded;
        DisplayModeChanged += (_, _) =>
        {
            // Closing it in a narrow window would otherwise count in a wide one too.
            IsPaneOpen = DisplayMode == NavigationViewDisplayMode.Expanded;
            Apply(animate: false);
        };
        PaneClosing += (_, e) => e.Cancel = DisplayMode == NavigationViewDisplayMode.Expanded;
        SelectionChanged += (_, _) => PlaceChosen(animate: true);
        _opening.Tick += (_, _) => SetOpen(true);
        _closing.Tick += (_, _) => SetOpen(false);
        _leaving.Tick += (_, _) => StopHovering();
    }

    /// <summary>Opened or closed. Not used in a narrow window, where Windows shows the tabs over the page.</summary>
    public event Action? OpenChanged;

    public bool IsOpen { get; private set; }

    /// <summary>Lets the highlight follow the mouse to a tab.</summary>
    public void Watch(NavigationViewItem tab)
    {
        tab.PointerEntered += (_, e) =>
        {
            if (e.Pointer.PointerDeviceType != PointerDeviceType.Touch)
            {
                Hover(tab);
            }
        };

        // There is a small gap between two tabs.
        tab.PointerExited += (_, _) => _leaving.Start();
        tab.Loaded += (_, _) => PutBadgeOnIcon(tab);
    }

    private static Border CreateHighlight(string style) => new() { Style = (Style)Application.Current.Resources[style] };

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_pane is not null)
        {
            return;
        }

        _tabs = (Grid)GetTemplateChild("PaneContentGrid");
        _pane = Show.Parent<Grid>(_tabs);
        while (_pane is { Name: not "PaneRoot" })
        {
            _pane = Show.Parent<Grid>(_pane);
        }

        // Windows makes the corners at the page round, and the page would show there.
        ((SplitView)GetTemplateChild("RootSplitView")).CornerRadius = default;
        _logo = Show.Child<SidebarLogo>(_tabs);
        foreach (var highlight in new[] { _hover, _chosen })
        {
            Grid.SetRowSpan(highlight, _tabs.RowDefinitions.Count);
            _tabs.Children.Insert(0, highlight);
        }

        _hoverShape = Motion.Round(_hover);
        _chosenShape = Motion.Round(_chosen);
        Look.Follow(this, static sidebar =>
        {
            Motion.Round(sidebar._hoverShape, Look.Shapes.Round(14));
            Motion.Round(sidebar._chosenShape, Look.Shapes.Round(14));
        });
        _pane!.Children.Add(new Border { Style = (Style)Application.Current.Resources["SidebarEdgeStyle"], RenderTransform = _edge });

        _usualShape = _pane.Clip;
        _shape = new RectangleGeometry { Transform = _cut };
        _pane.SizeChanged += (_, _) => Cut();

        // The tabs move without a word when the app starts, or when one appears.
        _tabs.LayoutUpdated += (_, _) => PlaceChosen(animate: false);
        ((ScrollViewer)GetTemplateChild("MenuItemsScrollViewer")).ViewChanged += (_, _) =>
        {
            StopHovering();
            PlaceChosen(animate: false);
        };

        _pane.PointerEntered += (_, e) => SetOver(e.Pointer.PointerDeviceType != PointerDeviceType.Touch);
        _pane.PointerExited += (_, _) => SetOver(false);
        _pane.GotFocus += (_, e) => SetKeys((e.OriginalSource as Control)?.FocusState == FocusState.Keyboard);
        _pane.LostFocus += (_, _) => SetKeys(false);

        Cut();
        Apply(animate: false);
        PlaceChosen(animate: false);
        Motion.FadeIn(_chosen);
    }

    private void Cut() => _shape.Rect = new Rect(0, 0, _pane!.ActualWidth, _pane.ActualHeight);

    private void SetOver(bool isOver)
    {
        _isOver = isOver;
        Decide();
    }

    private void SetKeys(bool hasKeys)
    {
        _hasKeys = hasKeys;
        Decide();
    }

    /// <summary>Waits a moment, so the mouse can pass by, or slip off for an instant.</summary>
    private void Decide()
    {
        var isWanted = _isOver || _hasKeys;
        _opening.Stop();
        _closing.Stop();
        if (isWanted != IsOpen)
        {
            (isWanted ? _opening : _closing).Start();
        }
    }

    private void SetOpen(bool isOpen)
    {
        _opening.Stop();
        _closing.Stop();
        IsOpen = isOpen;
        Apply(animate: true);
        OpenChanged?.Invoke();
    }

    private void Apply(bool animate)
    {
        if (_pane is null)
        {
            return;
        }

        var isNarrow = DisplayMode == NavigationViewDisplayMode.Minimal;
        var isWide = isNarrow || IsOpen;
        var width = isWide ? OpenPaneLength : CompactPaneLength;

        // In a narrow window Windows slides the whole pane in and out, with a shape of its own.
        _pane.Clip = isNarrow ? _usualShape : _shape;
        Motion.SlideTo(width - OpenPaneLength, animate, _cut, _edge);
        Motion.WidenTo((float)(width - 2 * Inset), animate, _hoverShape, _chosenShape);
        _logo?.SetWide(isWide);
    }

    private void Hover(NavigationViewItem tab)
    {
        _leaving.Stop();
        Motion.GlideTo(_hover, PlaceOf(tab), animate: _isHovering);
        if (!_isHovering)
        {
            _isHovering = true;
            Motion.FadeTo(_hover, 1);
        }
    }

    private void StopHovering()
    {
        _leaving.Stop();
        if (_isHovering)
        {
            _isHovering = false;
            Motion.FadeTo(_hover, 0);
        }
    }

    private void PlaceChosen(bool animate)
    {
        if (_pane is not null && SelectedItem is NavigationViewItem { ActualHeight: > 0 } tab && PlaceOf(tab) is var place && place != _chosenPlace)
        {
            _chosenPlace = place;
            Motion.GlideTo(_chosen, place, animate);
        }
    }

    private Vector3 PlaceOf(NavigationViewItem tab)
    {
        var top = tab.TransformToVisual(_tabs).TransformPoint(default).Y;
        return new Vector3((float)Inset, (float)(top + (tab.ActualHeight - _hover.Height) / 2), 0);
    }

    /// <summary>Windows puts it at the far end of an open tab, which the strip cuts off.</summary>
    private static void PutBadgeOnIcon(NavigationViewItem tab)
    {
        if (Show.Child<ContentPresenter>(tab, "InfoBadgePresenter") is { } badge)
        {
            Grid.SetColumn(badge, 0);
            badge.HorizontalAlignment = HorizontalAlignment.Left;
            badge.VerticalAlignment = VerticalAlignment.Top;
            badge.Margin = new Thickness(36, 7, 0, 0);
        }
    }
}
