using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Numerics;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace InstagramDesktop.App.Controls;

/// <summary>Stands next to the feed in a wide window: the user's account, their latest conversations and people to follow.</summary>
public sealed partial class HomeRail : UserControl
{
    public const double Wide = 320;
    private const int MostThreads = 4;
    private const int MostPeople = 5;

    private readonly HomeFeed _feed = App.Services.GetRequiredService<HomeFeed>();
    private readonly InboxFeed _inbox = App.Services.GetRequiredService<InboxFeed>();
    private readonly SearchFeed _search = App.Services.GetRequiredService<SearchFeed>();
    private readonly SettingsStore _settings = App.Services.GetRequiredService<SettingsStore>();
    private readonly ObservableCollection<ChatThread> _threads = [];

    public HomeRail()
    {
        InitializeComponent();
        Threads.ItemsSource = _threads;
        Show.WhileLoaded(
            this,
            () =>
            {
                _feed.PropertyChanged += OnFeedChanged;
                _inbox.Threads.CollectionChanged += OnThreadsChanged;
                ShowAccount();
                Messages.Visibility = Show.When(ShowsChats);
                ShowThreads();
                _ = LoadAsync();
            },
            () =>
            {
                _feed.PropertyChanged -= OnFeedChanged;
                _inbox.Threads.CollectionChanged -= OnThreadsChanged;
            });
    }

    /// <summary>Whether everything fits, so the mouse wheel is free for the feed.</summary>
    public bool FitsHeight => Scroller.ScrollableHeight < 1;

    private bool ShowsChats => _settings.Current.ShowsChatsOnHome;

    private async Task LoadAsync()
    {
        _ = LoadPeopleAsync();
        await _inbox.RefreshAsync();
        ShowThreads();

        // Someone without conversations, or without a connection, does not need an empty box. If another part of the app is reading them, they still come.
        Reveal(Messages, ShowsChats && (_threads.Count > 0 || _inbox.IsLoading));
    }

    private async Task LoadPeopleAsync()
    {
        var people = _search.Suggested;
        await people.EnsureLoadedAsync();
        People.ItemsSource = people.Items.Take(MostPeople).ToArray();
        Reveal(Suggestions, people.Count > 0);
    }

    private void ShowAccount()
    {
        if (_feed.OwnUsername is { Length: > 0 } username)
        {
            Avatar.Source = Show.SmallPicture(_feed.OwnPicture, 52);
            Username.Text = username;
            AutomationProperties.SetName(AccountButton, $"{username}, view your profile");
            AccountButton.IsEnabled = PictureButton.IsEnabled = true;
        }
    }

    private void ShowThreads()
    {
        _inbox.Threads.Take(MostThreads).ToArray().MergeInto(_threads, thread => thread.Id, thread => thread.ToString());
        if (_threads.Count > 0)
        {
            Waiting.Visibility = Visibility.Collapsed;
            Reveal(Messages, ShowsChats);
            Reveal(Threads, true);
        }
    }

    private static void Reveal(FrameworkElement part, bool isShown)
    {
        if (isShown && part.Visibility == Visibility.Collapsed)
        {
            Motion.Enter(part, from: new Vector3(0, 12, 0));
        }

        part.Visibility = Show.When(isShown);
    }

    private void OnFeedChanged(object? sender, PropertyChangedEventArgs e) => ShowAccount();

    // One update of the inbox changes several rows.
    private void OnThreadsChanged(object? sender, NotifyCollectionChangedEventArgs e) => DispatcherQueue.TryEnqueue(ShowThreads);

    private void OnPictureClick(object sender, RoutedEventArgs e) => _ = Show.Window.OpenFaceAsync(this, Username.Text);

    private void OnAccountClick(object sender, RoutedEventArgs e) => Show.Window.Open($"/{Username.Text}/");

    private void OnThreadClick(object sender, RoutedEventArgs e) => Show.Window.OpenChat((ChatThread)((Button)sender).Tag);

    private void OnAllMessagesClick(object sender, RoutedEventArgs e) => Show.Window.Open("/direct/inbox/");

    private void OnAllSuggestionsClick(object sender, RoutedEventArgs e) => Show.Window.OpenSide("Suggested for you", new PeopleBody(_search.Suggested));
}
