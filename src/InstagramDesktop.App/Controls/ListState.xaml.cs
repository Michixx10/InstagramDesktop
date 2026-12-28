using System.ComponentModel;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace InstagramDesktop.App.Controls;

/// <summary>Stands below a list. It loads the next page before the user gets there, and says if the list is loading, empty or broken.</summary>
public sealed partial class ListState : UserControl
{
    private ScrollViewer? _scroller;

    public ListState()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            _scroller = Show.Parent<ScrollViewer>(this);
            _scroller?.ViewChanged += OnScrolled;
            _scroller?.SizeChanged += OnResized;
            Watch(Source);
        };
        Unloaded += (_, _) =>
        {
            _scroller?.ViewChanged -= OnScrolled;
            _scroller?.SizeChanged -= OnResized;
            Source?.PropertyChanged -= OnSourceChanged;
        };
    }

    public IPagedList? Source
    {
        get;
        set
        {
            field?.PropertyChanged -= OnSourceChanged;
            field = value;
            if (IsLoaded)
            {
                Watch(value);
            }
        }
    }

    public string Icon { get; set; } = "";

    public string Title { get; set; } = "";

    public string Text { get; set; } = "";

    /// <summary>Stands in a small card, where it takes little room.</summary>
    public bool IsSmall { get; set; }

    /// <summary>What the button below an error says.</summary>
    public string RetryText
    {
        set => Retry.Content = value;
    }

    private void Watch(IPagedList? source)
    {
        source?.PropertyChanged -= OnSourceChanged;
        source?.PropertyChanged += OnSourceChanged;
        Update();
    }

    private void OnSourceChanged(object? sender, PropertyChangedEventArgs e) => Update();

    private void Update()
    {
        if (Source is not { } source)
        {
            return;
        }

        var isFirst = source.Count == 0;
        var isEmpty = isFirst && !source.HasMore && !source.IsLoading;
        Root.MinHeight = (isFirst, IsSmall) switch { (true, true) => 200, (true, false) => 320, (false, true) => 0, _ => 96 };
        Ring.Width = Ring.Height = isFirst ? 56 : 32;
        Ring.Visibility = Show.When(source.IsLoading);
        Ring.IsBusy = source.IsLoading;
        Empty.Visibility = Show.When(isEmpty && source.Error.Length == 0);
        EmptyIcon.Glyph = Icon;
        EmptyIcon.Visibility = Show.WhenText(Icon);
        EmptyTitle.Text = Title;
        Show.Text(EmptyText, Text);
        Problem.Visibility = Show.WhenText(source.Error);
        ProblemText.Text = source.Error;
        LoadLater();
    }

    private void OnScrolled(object? sender, ScrollViewerViewChangedEventArgs e) => LoadIfNear();

    private void OnResized(object sender, SizeChangedEventArgs e) => LoadLater();

    /// <summary>Checks once new items have their place in the list.</summary>
    private void LoadLater() => DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, LoadIfNear);

    private void LoadIfNear()
    {
        // After an error, the user decides. An empty list always loads: this may still stand below the long one it replaces.
        if (IsLoaded && Source is { IsLoading: false, HasMore: true, Error.Length: 0 } source
            && (_scroller is null || source.Count == 0 || TransformToVisual(_scroller).TransformPoint(new Point()).Y < 4 * Math.Max(_scroller.ViewportHeight, 200)))
        {
            _ = source.LoadMoreAsync();
        }
    }

    private void OnRetryClick(object sender, RoutedEventArgs e) => _ = Source!.LoadMoreAsync();
}
