using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace InstagramDesktop.App.Controls;

/// <summary>A row of round pictures that open stories or highlights.</summary>
public sealed partial class StoryRow : UserControl
{
    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
        nameof(ItemsSource), typeof(object), typeof(StoryRow), new PropertyMetadata(null));

    public StoryRow() => InitializeComponent();

    /// <summary>A list of <see cref="IStoryBubble"/>.</summary>
    public object? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    private void OnStoryClick(object sender, RoutedEventArgs e) =>
        Show.Window.OpenStories((IStoryBubble)((Button)sender).Tag, [.. ((IEnumerable<IStoryBubble>)ItemsSource!)]);

    private void OnPreviousClick(object sender, RoutedEventArgs e) => ScrollBy(-0.8);

    private void OnNextClick(object sender, RoutedEventArgs e) => ScrollBy(0.8);

    private void ScrollBy(double part) =>
        Scroller.ChangeView(Scroller.HorizontalOffset + (Scroller.ViewportWidth * part), null, null);

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        // The row would turn a normal wheel sideways and stop the page whenever the pointer crosses it.
        var wheel = e.GetCurrentPoint(null).Properties;
        if (!wheel.IsHorizontalMouseWheel && Show.Parent<ScrollViewer>(this) is { } page)
        {
            page.ChangeView(null, page.VerticalOffset - wheel.MouseWheelDelta, null);
            e.Handled = true;
        }
    }

    private void OnScrolled(object sender, ScrollViewerViewChangedEventArgs e) => ShowButtons();

    private void OnResized(object sender, SizeChangedEventArgs e) => DispatcherQueue.TryEnqueue(ShowButtons);

    private void ShowButtons()
    {
        PreviousButton.Visibility = Scroller.HorizontalOffset > 1 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Visibility = Scroller.HorizontalOffset < Scroller.ScrollableWidth - 1 ? Visibility.Visible : Visibility.Collapsed;
    }
}
