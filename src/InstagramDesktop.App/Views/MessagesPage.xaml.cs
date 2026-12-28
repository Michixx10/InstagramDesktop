using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.Json;
using InstagramDesktop.App.Controls;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace InstagramDesktop.App.Views;

/// <summary>The user's conversations and notes, with the open conversation next to them.</summary>
public sealed partial class MessagesPage : Page, INativePage
{
    // Narrower than this, the page shows either the list or a conversation.
    private const double RoomForBoth = 720;

    private readonly InboxFeed _inbox = App.Services.GetRequiredService<InboxFeed>();
    private readonly PostActions _actions = App.Services.GetRequiredService<PostActions>();
    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly ObservableCollection<ThreadPlace> _places = [];
    private bool _showsRequests;
    private bool _isUpdating;

    public MessagesPage()
    {
        InitializeComponent();
        List.ItemsSource = _places;
        State.Source = _inbox;
        List.ContainerContentChanging += (_, e) =>
        {
            if (e.Item is ThreadPlace place)
            {
                AutomationProperties.SetName(e.ItemContainer, ThreadView.Describe(place.Item));
            }
        };
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            _ = FindAsync();
        };
        Show.WhileLoaded(this, () =>
        {
            _inbox.PropertyChanged += OnInboxChanged;
            _inbox.Threads.CollectionChanged += OnListsChanged;
            _inbox.Requests.CollectionChanged += OnListsChanged;
            _inbox.Notes.CollectionChanged += OnListsChanged;
            Update();
            ShowSelected();
        }, () =>
        {
            _inbox.PropertyChanged -= OnInboxChanged;
            _inbox.Threads.CollectionChanged -= OnListsChanged;
            _inbox.Requests.CollectionChanged -= OnListsChanged;
            _inbox.Notes.CollectionChanged -= OnListsChanged;
        });
        Unloaded += (_, _) =>
        {
            IsOnScreen = false;

            // The conversation outlives the page and would go on telling it about every change.
            Chat.Chat = null;
        };
    }

    public bool IsOnScreen
    {
        get;
        set
        {
            field = value;
            _inbox.IsWatched = value;
            Chat.Chat?.IsWatched = value;
        }
    }

    private bool HasRoomForBoth => ActualWidth is 0 or >= RoomForBoth;

    public void GoToTopOrRefresh()
    {
        if (Show.Child<ScrollViewer>(List) is { } scroller)
        {
            Show.TopOrRefresh(scroller, _inbox);
        }
    }

    public bool CloseTop()
    {
        if (HasRoomForBoth || _inbox.Selected is null)
        {
            return false;
        }

        _inbox.Select(null);
        return true;
    }

    private void OnInboxChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(InboxFeed.Selected))
        {
            ShowSelected();
        }
    }

    private void OnListsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // A refresh changes several at once, so this waits until it is done.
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

    private void Update()
    {
        var own = _inbox.Notes.FirstOrDefault(note => note.Username == _actions.OwnUsername);
        OwnNote.Note = own;
        var others = _inbox.Notes.Where(note => note != own).ToArray();
        if (NoteList.ItemsSource is not ChatNote[] shown || !shown.SequenceEqual(others))
        {
            NoteList.ItemsSource = others;
        }

        var count = _inbox.Requests.Count;
        _showsRequests &= count > 0;
        RequestsButton.Visibility = Show.WhenAny(count);
        RequestsButton.Content = _showsRequests ? "Back to messages" : $"Requests ({count})";

        // The open conversation is marked as read a moment after each message. Until then, it must not look unread.
        var open = _inbox.Selected?.Thread.Id;
        (_showsRequests ? _inbox.Requests : _inbox.Threads).Select(thread => thread.Id == open ? thread with { IsUnread = false } : thread).ToArray()
            .MergeInto(_places, thread => new ThreadPlace(thread), thread => thread.Id, InboxFeed.Look);

        // Moving a conversation in the list takes its mark away.
        List.SelectedItem = _places.FirstOrDefault(place => place.Item.Id == open);
    }

    private void ShowSelected()
    {
        var chat = _inbox.Selected;
        if (Chat.Chat != chat)
        {
            Chat.Chat?.IsWatched = false;
            Chat.Chat = chat;
            chat?.IsWatched = IsOnScreen;
            if (chat is { IsRequest: false })
            {
                Chat.FocusBox();
            }
        }

        Chat.Visibility = Show.WhenSet(chat);
        Nothing.Visibility = Show.When(chat is null);
        Update();
        Arrange();
    }

    private void Arrange()
    {
        var isWide = HasRoomForBoth;
        var showsChat = isWide || _inbox.Selected is not null;
        var showsList = isWide || !showsChat;
        ListColumn.Width = showsList ? isWide ? new GridLength(Math.Clamp(ActualWidth * 0.36, 280, 380)) : new GridLength(1, GridUnitType.Star) : new GridLength(0);
        ChatColumn.Width = showsChat ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Inbox.Visibility = Show.When(showsList);
        Conversation.Visibility = Show.When(showsChat);
        Chat.HasBackButton = !isWide;
    }

    private async Task FindAsync()
    {
        var words = Search.Text.Trim();
        Results.Visibility = Show.WhenText(words);
        List.Visibility = Show.Unless(words.Length > 0);

        // One letter is in every conversation.
        var messages = words.Length > 1 ? _chats.FindMessages(words) : null;
        Found.Visibility = Show.WhenSet(messages);
        FoundList.ItemsSource = messages?.Items;
        FoundState.Source = messages;
        if (words.Length == 0)
        {
            return;
        }

        Recipient[] known = [.. _inbox.Threads
            .Where(thread => thread.Title.Contains(words, StringComparison.CurrentCultureIgnoreCase) || thread.People.Any(person => person.Username.Contains(words, StringComparison.OrdinalIgnoreCase)))
            .Select(thread => new Recipient("", thread.Id, thread.Title, thread.IsGroup ? $"{thread.People.Count + 1} people" : thread.People.FirstOrDefault()?.Username ?? "", thread.Avatars.FirstOrDefault()))];
        People.ItemsSource = known;
        try
        {
            var found = await _chats.FindRecipientsAsync(words);
            if (words == Search.Text.Trim())
            {
                People.ItemsSource = known.Concat(found.Where(person => known.All(thread => thread.Details != person.Details || person.Details.Length == 0))).ToArray();
            }
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            // The known conversations stay.
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (List.SelectedItem is ThreadPlace place && place.Item.Id != _inbox.Selected?.Thread.Id)
        {
            _inbox.Select(place.Item, isRequest: _showsRequests);
        }
    }

    private void OnMenuRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        // The keyboard asks for the menu of the row, a mouse for that of something inside it.
        var source = (DependencyObject)e.OriginalSource;
        if (_showsRequests || (source as ListViewItem ?? Show.Parent<ListViewItem>(source)) is not { } row || List.ItemFromContainer(row) is not ThreadPlace { Item: var thread })
        {
            return;
        }

        e.Handled = true;
        var menu = new MenuFlyout();
        PostMenu.Add(menu, thread.IsPinned ? "Unpin" : "Pin to the top", thread.IsPinned ? "\uE77A" : "\uE718", () => _ = _inbox.SetPinnedAsync(thread, !thread.IsPinned));
        if (!thread.IsUnread)
        {
            PostMenu.Add(menu, "Mark as unread", "\uE715", () => _ = _inbox.MarkUnreadAsync(thread));
        }

        menu.ShowAt(row, new FlyoutShowOptions { Position = e.TryGetPosition(row, out var point) ? point : null });
    }

    private void OnResultClick(object sender, ItemClickEventArgs e)
    {
        Search.Text = "";
        _ = _inbox.SelectWithAsync([(Recipient)e.ClickedItem]);
    }

    private async void OnHitPicked(MessageHit hit)
    {
        // The results stay, because the first one is not always the right one.
        var words = Search.Text.Trim();
        if (await _inbox.SelectAsync(hit) is not { } chat)
        {
            return;
        }

        if (hit.MessageId.Length > 0)
        {
            await chat.GoToAsync(hit.MessageId);
        }
        else
        {
            Show.Window.OpenSide("Search in conversation", new ChatSearchBody(chat.Thread, words));
        }
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        _typing.Stop();
        _typing.Start();
    }

    private void OnNewClick(object sender, RoutedEventArgs e) =>
        Show.Window.OpenSide("New message", new ShareBody("Chat", people => _ = _inbox.SelectWithAsync(people)));

    private void OnRequestsClick(object sender, RoutedEventArgs e)
    {
        _showsRequests = !_showsRequests;
        Update();
    }

    private void OnNotesWheel(object sender, PointerRoutedEventArgs e)
    {
        // The row would turn a normal wheel sideways and stop the list whenever the pointer crosses it.
        var wheel = e.GetCurrentPoint(null).Properties;
        if (!wheel.IsHorizontalMouseWheel && Show.Child<ScrollViewer>(List) is { } list)
        {
            list.ChangeView(null, list.VerticalOffset - wheel.MouseWheelDelta, null);
            e.Handled = true;
        }
    }

    private void OnChatClosed() => _inbox.Select(null);

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Arrange();
}
