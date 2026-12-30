using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.UI.Xaml;

namespace InstagramDesktop.App.Services;

/// <summary>The user's conversations, requests and the notes of others. It keeps itself fresh while someone looks at it. Use this class on the UI thread only.</summary>
public sealed partial class InboxFeed : ObservableObject, IPagedList
{
    // Instagram allows no more.
    private const int MostPinned = 3;

    private static readonly TimeSpan BetweenReads = TimeSpan.FromSeconds(20);

    // With a live connection, it only looks now and then for what was missed.
    private const int LiveTicks = 9;
    private const int ActiveTicks = 3;

    // Several things often happen at once, such as a message and that it was read.
    private static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(200);

    private readonly Chats _chats;
    private readonly LiveChats _live;
    private readonly PostActions _actions;
    private readonly FeatureLog _features;
    private readonly DispatcherTimer _timer = new() { Interval = BetweenReads };
    private readonly DispatcherTimer _soon = new() { Interval = Soon };
    private readonly Dictionary<string, ChatFeed> _open = [];
    private readonly HashSet<string> _marked = [];
    private readonly PrivateStore<Dictionary<string, string>> _unsentStore;
    private readonly Dictionary<string, string> _unsent;
    private readonly DispatcherTimer _typingPause = new() { Interval = TimeSpan.FromSeconds(1) };
    private IReadOnlyDictionary<string, ActiveSign> _active = new Dictionary<string, ActiveSign>();
    private int _ticks;
    private string _mailbox = "";
    private string? _next;
    private int _version;

    public InboxFeed(Chats chats, LiveChats live, PostActions actions, FeatureLog features, WebSession session, PrivateStore<Dictionary<string, string>> unsent)
    {
        _unsentStore = unsent;
        _unsent = unsent.Load() ?? [];
        _typingPause.Tick += (_, _) => SaveUnsent();
        _chats = chats;
        _live = live;
        _actions = actions;
        _features = features;
        _timer.Tick += (_, _) =>
        {
            _ticks++;
            _ = !live.IsOn || _ticks % LiveTicks == 0 ? LookAgainAsync() : null;
            _ = _ticks % ActiveTicks == 0 ? ReadActiveAsync() : null;
        };
        _soon.Tick += (_, _) =>
        {
            if (!IsLoading)
            {
                _soon.Stop();
                _ = RefreshAsync();
            }
        };
        live.Heard += OnHeard;
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WebSession.State) && session.State == SessionState.SignedOut)
            {
                _version++;
                Selected = null;
                _open.Clear();
                _typingPause.Stop();
                _unsent.Clear();
                unsent.Delete();
                _active = new Dictionary<string, ActiveSign>();
                Threads.Clear();
                Requests.Clear();
                Notes.Clear();
                _next = null;
                _mailbox = "";
                HasMore = true;
            }
        };
    }

    /// <summary>The newest conversations were read.</summary>
    public event Action? Refreshed;

    /// <summary>Someone has become active, or has left.</summary>
    public event Action? ActiveChanged;

    public ObservableCollection<ChatThread> Threads { get; } = [];

    /// <summary>Conversations that wait for the user's OK.</summary>
    public ObservableCollection<ChatThread> Requests { get; } = [];

    public ObservableCollection<ChatNote> Notes { get; } = [];

    public int Count => Threads.Count;

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    public bool IsRefreshing => false;

    [ObservableProperty]
    public partial bool HasMore { get; private set; } = true;

    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    /// <summary>The conversation that is open, or null.</summary>
    [ObservableProperty]
    public partial ChatFeed? Selected { get; private set; }

    /// <summary>Whether someone looks at the inbox, so it should stay fresh.</summary>
    public bool IsWatched
    {
        get => _timer.IsEnabled;
        set
        {
            if (value == _timer.IsEnabled)
            {
                return;
            }

            if (value)
            {
                _timer.Start();
                _ = RefreshAsync();
                _ = ReadExtrasAsync();
                _ = ReadActiveAsync();
            }
            else
            {
                _timer.Stop();
            }
        }
    }

    /// <summary>Opens a conversation, or none for null. What the user has typed there stays until they send it.</summary>
    public void Select(ChatThread? thread, bool isRequest = false)
    {
        if (thread is null)
        {
            Selected = null;
            return;
        }

        Selected = ChatOf(thread, isRequest);
    }

    private ChatFeed ChatOf(ChatThread thread, bool isRequest = false)
    {
        if (!_open.TryGetValue(thread.Id, out var chat))
        {
            _open[thread.Id] = chat = new ChatFeed(_chats, _live, _actions, thread) { IsRequest = isRequest, Draft = _unsent.GetValueOrDefault(thread.Id, "") };
            chat.Sent += () => _ = RefreshAsync();
            chat.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ChatFeed.Draft))
                {
                    KeepUnsent(thread.Id, chat.Draft);
                }
            };
        }

        return chat;
    }

    private void KeepUnsent(string threadId, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            _unsent.Remove(threadId);
        }
        else
        {
            _unsent[threadId] = text;
        }

        // Saving at every letter would write the file all the time.
        _typingPause.Stop();
        _typingPause.Start();
    }

    /// <summary>Keeps what the user has typed but not sent, if that has changed.</summary>
    public void SaveUnsent()
    {
        if (!_typingPause.IsEnabled)
        {
            return;
        }

        _typingPause.Stop();
        if (_unsent.Count > 0)
        {
            _unsentStore.Save(_unsent);
        }
        else
        {
            _unsentStore.Delete();
        }
    }

    /// <summary>Sends a message without opening its conversation. If that fails, the message waits there to be tried again.</summary>
    /// <returns>What went wrong, or null.</returns>
    public async Task<string?> AnswerAsync(string threadId, string text)
    {
        try
        {
            var thread = await FindAsync(threadId);
            return await ChatOf(thread).AnswerAsync(text) ? null : $"Your message to {thread.Title} was not sent";
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            return "Your message was not sent";
        }
    }

    private async Task<ChatThread> FindAsync(string id) => Threads.FirstOrDefault(thread => thread.Id == id)
        ?? (await _chats.ReadThreadAsync(id)).Thread
        ?? throw new InstagramException("This conversation could not be opened.");

    /// <summary>Opens the conversation with one person, or with a group. It is empty if they have never written.</summary>
    public async Task SelectWithAsync(IReadOnlyList<Recipient> people)
    {
        try
        {
            var id = people is [{ ThreadId.Length: > 0 } known] ? known.ThreadId : await _chats.OpenThreadAsync(people.Select(person => person.UserId).Where(user => user.Length > 0));
            Select(await FindAsync(id));
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            _actions.Report("This conversation could not be opened.");
        }
    }

    /// <summary>Opens the conversation that a search in messages found.</summary>
    /// <returns>Null if that did not work.</returns>
    public async Task<ChatFeed?> SelectAsync(MessageHit hit)
    {
        ChatThread? Known() => Threads.FirstOrDefault(thread => thread.ReadId == hit.ReadId);

        // The search does not say what opens a group, but the inbox does once it has loaded that far.
        // shortcut: gives up after ten pages, find out how the website opens an old group if that is too few.
        for (var pages = 0; Known() is null && hit.ThreadId.Length == 0 && HasMore && pages < 10; pages++)
        {
            while (IsLoading)
            {
                await Task.Delay(50);
            }

            await LoadMoreAsync();
        }

        if (Known() is { } known)
        {
            Select(known);
        }
        else if (hit.ThreadId.Length > 0)
        {
            await SelectWithAsync([new Recipient("", hit.ThreadId, "", "", null)]);
        }
        else
        {
            _actions.Report("This conversation could not be opened.");
        }

        return Selected?.Thread.ReadId == hit.ReadId ? Selected : null;
    }

    public Task AcceptAsync(ChatFeed chat) => TryAsync(async () =>
    {
        await _chats.AcceptAsync(chat.Thread);
        chat.IsRequest = false;
        Remove(Requests, chat.Thread);
        await RefreshAsync();
    }, "This request could not be accepted.");

    /// <summary>Removes a conversation from the user's own inbox.</summary>
    public Task DeleteAsync(ChatThread thread) => TryAsync(async () =>
    {
        await _chats.DeleteAsync(thread);
        Forget(thread);
    }, "This conversation could not be deleted.");

    public Task LeaveAsync(ChatThread thread) => TryAsync(async () =>
    {
        await _chats.LeaveAsync(thread);
        Forget(thread);
    }, "You could not leave this group.");

    /// <summary>Shows a changed conversation at once, and takes the change back if Instagram refuses it.</summary>
    public async Task ChangeAsync(ChatThread before, ChatThread after, Func<Chats, Task> send, string problem)
    {
        Show(after);
        if (!await TryAsync(() => send(_chats), problem))
        {
            Show(before);
        }

        void Show(ChatThread thread)
        {
            if (Threads.ToList().FindIndex(other => other.Id == thread.Id) is >= 0 and var index)
            {
                Threads[index] = thread;
                this.Show([.. Threads]);
            }

            _open.GetValueOrDefault(thread.Id)?.Change(thread);
        }
    }

    /// <summary>Keeps a conversation above all others, or lets it go.</summary>
    public async Task SetPinnedAsync(ChatThread thread, bool isOn)
    {
        if (isOn && Threads.Count(other => other.IsPinned) >= MostPinned)
        {
            _actions.Report($"You can only pin {MostPinned} conversations. Unpin another one first.");
            return;
        }

        await ChangeAsync(thread, thread with { IsPinned = isOn }, chats => chats.SetPinnedAsync(thread, isOn), $"This conversation could not be {(isOn ? "pinned" : "unpinned")}.");
        await RefreshAsync();
    }

    public Task MarkUnreadAsync(ChatThread thread)
    {
        if (Selected?.Thread.Id == thread.Id)
        {
            // Whoever looks at it reads it again.
            Selected = null;
        }

        return ChangeAsync(thread, thread with { IsUnread = true }, chats => chats.MarkUnreadAsync(thread), "This conversation could not be marked as unread.");
    }

    public Task ShareNoteAsync(string text, bool isForCloseFriends, Song? song) => TryAsync(async () =>
    {
        await _chats.ShareNoteAsync(text, isForCloseFriends, song);
        await ReadExtrasAsync();
    }, "Your note could not be shared.");

    public Task DeleteNoteAsync(ChatNote note) => TryAsync(async () =>
    {
        await _chats.DeleteNoteAsync(note);
        Notes.Remove(note);
    }, "Your note could not be deleted.");

    public Task ReplyToNoteAsync(ChatNote note, string text) => TryAsync(async () =>
    {
        await _chats.ReplyToNoteAsync(note, text);
        _actions.Report("Sent.");
        await RefreshAsync();
    }, "Your reply could not be sent.");

    public Task<bool> ReplyToRepostAsync(FriendAction repost, string text) => TryAsync(async () =>
    {
        await _chats.ReplyToRepostAsync(repost, text);
        _actions.Report("Sent.");
        await RefreshAsync();
    }, "Your message could not be sent.");

    /// <summary>Answers a friend who liked a post or wrote below it. The website can't do that, so they get the post together with the words.</summary>
    public Task<bool> ReplyToFriendAsync(FeedPost post, Person friend, string text) => TryAsync(async () =>
    {
        await _chats.SendPostAsync(post, 0, new Recipient(friend.Id, "", friend.Username, friend.FullName, friend.Avatar), text);
        _actions.Report("Sent.");
        await RefreshAsync();
    }, "Your message could not be sent.");

    /// <summary>Shows what the last visit left until Instagram has answered.</summary>
    public void Preload(IReadOnlyList<ChatThread> threads) => Show(threads);

    public Task LoadMoreAsync() => Threads.Count == 0 ? RefreshAsync() : ReadOlderAsync();

    /// <summary>For timers. Does nothing for a while after Instagram has refused something.</summary>
    public Task LookAgainAsync() => _chats.IsSlowedDown ? Task.CompletedTask : RefreshAsync();

    public Task RefreshAsync() => ReadAsync(async () =>
    {
        var batch = await _chats.ReadInboxAsync();
        return () =>
        {
            // Older ones that were loaded before stay below the new first page. All pinned ones are on it, however old they are.
            var ids = batch.Threads.Select(thread => thread.Id).ToHashSet();
            var isFirst = _mailbox.Length == 0;
            var oldest = batch.Threads.Where(thread => !thread.IsPinned).Select(thread => thread.LastAt).DefaultIfEmpty(DateTimeOffset.MinValue).Min();
            var older = Threads.Where(thread => !ids.Contains(thread.Id) && thread.LastAt < oldest).OrderByDescending(thread => thread.LastAt);
            Show([.. batch.Threads, .. older.Select(thread => thread with { IsPinned = false })]);
            if (isFirst)
            {
                (_mailbox, _next) = (batch.MailboxId, batch.Next);
                HasMore = _next is not null;
            }

            Refreshed?.Invoke();
            _ = MarkReadAsync(batch.Threads);
        };
    });

    /// <summary>Tells Instagram what the user has read, where its counter only waits for that. Nobody else learns anything new from this.</summary>
    private async Task MarkReadAsync(IReadOnlyList<ChatThread> threads)
    {
        try
        {
            foreach (var thread in threads.Where(thread => thread.MarkUpTo.Length > 0 && _marked.Add(thread.MarkUpTo)))
            {
                await _chats.MarkReadAsync(thread, thread.MarkUpTo);
            }
        }
        catch (InstagramException)
        {
            Trace.TraceWarning("A conversation could not be marked as read.");
        }
    }

    public async Task ReadExtrasAsync()
    {
        try
        {
            var notes = await _chats.ReadNotesAsync();
            notes.OrderBy(note => note.Username != _actions.OwnUsername).ToArray().MergeInto(Notes, note => note.AuthorId, note => note.Id + note.Text);
            _features.Worked("notes");
            (await _chats.ReadRequestsAsync()).MergeInto(Requests, thread => thread.Id, thread => thread.Preview);
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            Trace.TraceWarning($"Notes or requests could not be loaded: {ex.GetType().Name}");
        }
    }

    /// <summary>What a conversation says about who is active, such as "Active now", or empty.</summary>
    public string DescribeActive(ChatThread thread) => ChatParser.DescribeActive(SignsOf(thread), thread.IsGroup, DateTimeOffset.Now);

    public bool IsActive(ChatThread thread) => SignsOf(thread).Any(sign => sign.IsActive);

    private ActiveSign[] SignsOf(ChatThread thread) => [.. thread.ContactIds.Where(_active.ContainsKey).Select(id => _active[id])];

    private async Task ReadActiveAsync()
    {
        try
        {
            var signs = await _chats.ReadActiveAsync(Threads.Append(Selected?.Thread).OfType<ChatThread>().SelectMany(thread => thread.ContactIds).Distinct()) ?? [];
            _active = signs.ToDictionary(sign => sign.ContactId);
            ActiveChanged?.Invoke();
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            Trace.TraceWarning($"Who is active could not be read: {ex.GetType().Name}");
        }
    }

    private void OnHeard(LiveNews news)
    {
        foreach (var chat in _open.Values.ToArray())
        {
            if (news.ThreadIds.Contains(chat.Thread.Id))
            {
                chat.OnNews([.. news.Messages.Where(item => item.ThreadId == chat.Thread.Id).Select(item => item.Message)]);
            }

            foreach (var sign in news.Typing.Where(sign => chat.IsWatched && sign.ReadId == chat.Thread.ReadId))
            {
                chat.OnTyping(sign);
            }
        }

        // Nobody has to know in the background that something was read or liked.
        if (news.HasMessage || (news.ThreadIds.Count > 0 && _timer.IsEnabled))
        {
            _soon.Start();
        }
    }

    private void Forget(ChatThread thread)
    {
        Remove(Threads, thread);
        Remove(Requests, thread);
        _open.Remove(thread.Id);
        KeepUnsent(thread.Id, "");
        if (Selected?.Thread.Id == thread.Id)
        {
            Selected = null;
        }
    }

    private static void Remove(ObservableCollection<ChatThread> list, ChatThread thread)
    {
        if (list.FirstOrDefault(other => other.Id == thread.Id) is { } known)
        {
            list.Remove(known);
        }
    }

    private async Task<bool> TryAsync(Func<Task> change, string problem)
    {
        try
        {
            await change();
            return true;
        }
        catch (InstagramException)
        {
            _actions.Report(problem);
            return false;
        }
    }

    private Task ReadOlderAsync() => _next is not { } next ? Task.CompletedTask : ReadAsync(async () =>
    {
        var batch = await _chats.ReadOlderThreadsAsync(_mailbox, next);
        return () =>
        {
            var before = Threads.Count;
            Show([.. Threads, .. batch.Threads]);
            _next = batch.Next;
            HasMore = _next is not null && _next != next && Threads.Count > before;
        };
    });

    private async Task ReadAsync(Func<Task<Action>> read)
    {
        if (IsLoading)
        {
            return;
        }

        var version = _version;
        IsLoading = true;
        Error = "";
        try
        {
            var show = await read();
            if (version == _version)
            {
                show();
                _features.Worked("messages");
            }
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            // An inbox that is there already does not need a message about one missed update.
            Trace.TraceWarning($"The inbox could not be loaded: {ex.GetType().Name}");
            Error = Threads.Count == 0 ? "Your messages could not be loaded." : "";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void Show(IReadOnlyList<ChatThread> threads) => threads.DistinctBy(thread => thread.Id).OrderByDescending(thread => thread.IsPinned).Select(WithPicture).ToArray().MergeInto(
        Threads, thread => thread.Id, Look);

    /// <summary>What the user sees of a conversation in a list, to tell whether it changed.</summary>
    public static string Look(ChatThread thread) =>
        $"{thread.Title}|{thread.Preview}|{thread.LastAt}|{thread.IsUnread}|{thread.IsMuted}|{thread.IsPinned}|{thread.Avatars.Count}";

    // The list leaves out the picture of the user, who is alone in a conversation with oneself.
    private ChatThread WithPicture(ChatThread thread) =>
        thread.People.Count == 0 && thread.Avatars.Count == 0 && _actions.OwnPicture is { } picture ? thread with { Avatars = [picture] } : thread;
}
