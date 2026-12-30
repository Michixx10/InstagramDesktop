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
        // The page always asks for what is new, so the list must not load on its own first.
        _ = _feed.OpenAsync();
        State.Source = _feed.Items;
        Show.WhileLoaded(
            this,
            () => { _feed.Requests.CollectionChanged += OnChanged; _feed.Items.Items.CollectionChanged += OnChanged; Update(); },
            () => { _feed.Requests.CollectionChanged -= OnChanged; _feed.Items.Items.CollectionChanged -= OnChanged; });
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

    private void OnChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        // A refresh adds them one by one, so this waits until all are there.
        if (!_isUpdating)
        {
            _isUpdating = true;
            DispatcherQueue.TryEnqueue(() =>
            {
                _isUpdating = false;
                Update();
            });
        }
    }

    private void OnKindChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) => Update();

    private void Update()
    {
        var chosen = Kinds.SelectedItem;
        bool IsChosen(ActivityKind kind) => kind switch
        {
            ActivityKind.Like => chosen == Likes,
            ActivityKind.Comment => chosen == Comments,
            ActivityKind.Follower or ActivityKind.FollowRequest => chosen == Follows,
            _ => false,
        };
        var isAll = chosen != Likes && chosen != Comments && chosen != Follows;
        var groups = _feed.Items.Items.Where(item => isAll || IsChosen(item.Kind)).GroupBy(item => item.Section).Select(group => new ActivityGroup(group.Key, [.. group])).ToArray();
        Sections.ItemsSource = groups;
        Kinds.Visibility = Show.WhenAny(_feed.Items.Count);

        var count = isAll || chosen == Follows ? _feed.Requests.Count : 0;
        Nothing.Visibility = Show.When(groups.Length + count == 0 && _feed.Items.Count > 0);
        RequestTitle.Visibility = RequestSection.Visibility = Show.WhenAny(count);
        RequestList.ItemsSource = _feed.Requests.Take(_showsAll ? count : FewRequests).ToArray();
        AllButton.Visibility = Show.When(count > FewRequests);
        AllButton.Content = _showsAll ? "Show fewer" : $"Show all {count}";
    }

    private void OnAllClick(object sender, RoutedEventArgs e)
    {
        _showsAll = !_showsAll;
        Update();
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e) => _ = _feed.AnswerAsync((Person)((Button)sender).Tag, isWelcome: true);

    private void OnDeleteClick(object sender, RoutedEventArgs e) => _ = _feed.AnswerAsync((Person)((Button)sender).Tag, isWelcome: false);
}
