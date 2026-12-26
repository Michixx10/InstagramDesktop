using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Views;

/// <summary>Likes, comments, new followers and requests to follow.</summary>
public sealed partial class ActivityPage : Page, INativePage
{
    // More requests than this would push the notifications off the page.
    private const int FewRequests = 2;

    private readonly ActivityFeed _feed = App.Services.GetRequiredService<ActivityFeed>();

    private bool _showsAll;
    private bool _isUpdating;

    public ActivityPage()
    {
        InitializeComponent();
        List.ItemsSource = _feed.Items.Items;

        // The page always asks for what is new, so the list must not load on its own first.
        _ = _feed.OpenAsync();
        State.Source = _feed.Items;
        Show.WhileLoaded(this, () => { _feed.Requests.CollectionChanged += OnRequestsChanged; UpdateRequests(); }, () => _feed.Requests.CollectionChanged -= OnRequestsChanged);
    }

    public bool IsOnScreen { get; set; }

    public void GoToTopOrRefresh()
    {
        if (Scroller.VerticalOffset > 0)
        {
            Scroller.ChangeView(null, 0, null);
        }
        else
        {
            _ = _feed.OpenAsync();
        }
    }

    public bool CloseTop() => false;

    private void OnRequestsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        // A refresh adds them one by one, so this waits until all are there.
        if (!_isUpdating)
        {
            _isUpdating = true;
            DispatcherQueue.TryEnqueue(() =>
            {
                _isUpdating = false;
                UpdateRequests();
            });
        }
    }

    private void UpdateRequests()
    {
        var count = _feed.Requests.Count;
        RequestSection.Visibility = Show.WhenAny(count);
        RequestList.ItemsSource = _feed.Requests.Take(_showsAll ? count : FewRequests).ToArray();
        AllButton.Visibility = Show.When(count > FewRequests);
        AllButton.Content = _showsAll ? "Show fewer" : $"Show all {count}";
    }

    private void OnAllClick(object sender, RoutedEventArgs e)
    {
        _showsAll = !_showsAll;
        UpdateRequests();
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e) => _ = _feed.AnswerAsync((Person)((Button)sender).Tag, isWelcome: true);

    private void OnDeleteClick(object sender, RoutedEventArgs e) => _ = _feed.AnswerAsync((Person)((Button)sender).Tag, isWelcome: false);
}
