using System.ComponentModel;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Views;

/// <summary>Finds people, hashtags, places and posts while the user types. Before that, it shows recent searches and suggestions.</summary>
public sealed partial class SearchPage : Page, INativePage
{
    private readonly SearchFeed _feed = App.Services.GetRequiredService<SearchFeed>();
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public SearchPage()
    {
        InitializeComponent();
        Box.Text = _feed.Words;
        RecentList.ItemsSource = _feed.Recent;
        SuggestedList.ItemsSource = _feed.Suggested.Items;
        SuggestedState.Source = _feed.Suggested;
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            _ = _feed.FindAsync(Box.Text);
        };
        Show.WhileLoaded(this, Start, Stop);
    }

    public bool IsOnScreen { get; set; }

    public void GoToTopOrRefresh()
    {
        Scroller.ChangeView(null, 0, null);
        Box.Focus(FocusState.Programmatic);
        Box.SelectAll();
    }

    public bool CloseTop()
    {
        if (Box.Text.Length == 0)
        {
            return false;
        }

        Box.Text = "";
        Box.Focus(FocusState.Programmatic);
        return true;
    }

    private void Start()
    {
        _feed.PropertyChanged += OnFeedChanged;
        _feed.Recent.CollectionChanged += OnRecentChanged;
        Update();
        _ = _feed.LoadRecentAsync();
        Box.Focus(FocusState.Programmatic);
        Box.Select(Box.Text.Length, 0);
    }

    private void Stop()
    {
        _typing.Stop();
        _feed.PropertyChanged -= OnFeedChanged;
        _feed.Recent.CollectionChanged -= OnRecentChanged;
    }

    private void OnFeedChanged(object? sender, PropertyChangedEventArgs e) => Update();

    private void OnRecentChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Update();

    private void Update()
    {
        RecentHeader.Visibility = Show.WhenAny(_feed.Recent.Count);
        var isSearch = !string.IsNullOrWhiteSpace(Box.Text);
        if (InstagramSite.LinkIn(Box.Text) is not null)
        {
            Before.Visibility = After.Visibility = Visibility.Collapsed;
            LinkHint.Visibility = Visibility.Visible;
            return;
        }

        LinkHint.Visibility = Visibility.Collapsed;
        Before.Visibility = Show.Unless(isSearch);
        After.Visibility = Show.When(isSearch);
        if (!ReferenceEquals(FoundList.ItemsSource, _feed.Found))
        {
            FoundList.ItemsSource = _feed.Found;
        }

        // While the next answer is on its way, the last one stays.
        var isFirst = _feed.Found is null && _feed.Error.Length == 0;
        Ring.Visibility = Show.When(isFirst);
        Ring.IsBusy = isFirst && isSearch;
        Show.Text(Problem, _feed.Error.Length > 0 ? _feed.Error : _feed.Found is [] && !_feed.IsLoading ? $"Nothing found for “{Box.Text.Trim()}”." : "");
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        _typing.Stop();
        if (Box.Text != _feed.Words && InstagramSite.LinkIn(Box.Text) is null)
        {
            _typing.Start();
        }

        Update();
    }

    private void OnBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var words = Box.Text.Trim();
        if (e.Key != VirtualKey.Enter || words.Length == 0)
        {
            return;
        }

        if (InstagramSite.LinkIn(words) is { } link)
        {
            Show.Window.Open(link);
            return;
        }

        // "@name" and "#tag" say exactly what the user wants. Anything else shows posts about it.
        var path = words[0] is '@' or '#' ? FeedText.Split(words).First().Path : null;
        var term = SearchFeed.About(words);
        OnPicked(new SearchHit(null, path is null ? term : term with { Path = path }));
    }

    private void OnPicked(SearchHit hit)
    {
        Show.Window.Open(hit.Key);
        _ = _feed.RememberAsync(hit);
    }

    private void OnRemoved(SearchHit hit) => _ = _feed.RemoveAsync(hit);

    private void OnClearClick(object sender, RoutedEventArgs e) => _ = _feed.ClearAsync();
}
