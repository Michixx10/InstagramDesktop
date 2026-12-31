using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;

namespace InstagramDesktop.App.Services;

/// <summary>A message as one line of the conversation.</summary>
/// <param name="Time">Stands above it after a pause, otherwise empty.</param>
/// <param name="IsFirst">The first of several messages that one person sent in a row.</param>
/// <param name="Status">Stands below it, such as "Seen", or is empty.</param>
/// <param name="Readers">Who of a group has read up to here and no further.</param>
/// <param name="IsWaiting">Stands there until the real message was read.</param>
/// <param name="IsSending">Instagram does not have it yet, and that takes a while.</param>
public sealed record ChatRow(
    ChatMessage Message, string Time, bool IsFirst, bool IsLast, bool ShowsName, string Status, IReadOnlyList<Person> Readers, bool IsWaiting = false, bool IsSending = false, bool HasFailed = false)
{
    /// <summary>What the user sees of it, to tell whether it changed.</summary>
    public string Look =>
        $"{Message.Text}|{Message.IsEdited}|{string.Concat(Message.Reactions)}|{Message.OwnReaction}|{Message.Attachments.Count}|{Time}|{IsFirst}|{IsLast}|{ShowsName}|{Status}|{string.Concat(Readers.Select(person => person.Id + ","))}|{IsWaiting}|{IsSending}|{HasFailed}";
}

/// <summary>One conversation. It keeps itself fresh while someone looks at it. Use this class on the UI thread only.</summary>
public sealed partial class ChatFeed : ObservableObject
{
    /// <summary>Instagram allows no more pinned messages in one conversation.</summary>
    public const int MostPinned = 3;

    // Without a live connection, the app asks this often. With one, it only looks now and then for what was missed.
    private static readonly TimeSpan BetweenReads = TimeSpan.FromSeconds(5);
    private const int LiveTicks = 12;

    // Instagram does not always say that someone has stopped typing.
    private static readonly TimeSpan LongestTyping = TimeSpan.FromSeconds(11);

    // The other end forgets it after a while, so the app tells it again this often.
    private static readonly TimeSpan BetweenTellings = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan Pause = TimeSpan.FromHours(1);

    // Most messages are sent before this. Words that come and go below each of them would only make the conversation jump.
    private static readonly TimeSpan SlowSending = TimeSpan.FromSeconds(2);

    // How often to ask for a message that was sent, each time a second later than before. Together half a minute.
    private const int MostTries = 7;

    private readonly Chats _chats;
    private readonly PostActions _actions;
    private readonly DispatcherTimer _timer = new() { Interval = BetweenReads };
    private readonly DispatcherTimer _typingTimer = new() { Interval = LongestTyping };
    private readonly HashSet<string> _typing = [];
    private DateTimeOffset _toldTypingAt;
    private int _ticks;
    private int _posting;
    private readonly List<Waiting> _waiting = [];

    // Which waiting message each real one has replaced.
    private readonly Dictionary<string, string> _replaced = [];
    private SortedDictionary<(DateTimeOffset At, string Id), ChatMessage> _messages = [];
    private string? _next;

    // The newest messages, while the user looks at old ones that are not connected to them.
    private (SortedDictionary<(DateTimeOffset At, string Id), ChatMessage> Messages, string? Next)? _newest;

    // Messages that Instagram has told about, but that were not read yet.
    private readonly HashSet<string> _heard = [];
    private string _readUpTo = "";
    private bool _isReading;
    private bool _hasNews;
    private bool _isRead;
    private bool _isAnswering;
    private bool _isThemeRead;
    private ChatTheme? _theme;
    private bool _isTryingTheme;

    public ChatFeed(Chats chats, LiveChats live, PostActions actions, ChatThread thread)
    {
        _chats = chats;
        _actions = actions;
        Thread = thread;
        _timer.Tick += (_, _) =>
        {
            if (!_chats.IsSlowedDown && (!live.IsOn || ++_ticks % LiveTicks == 0))
            {
                _ = ReadNewAsync();
            }
        };
        _typingTimer.Tick += (_, _) => ForgetTyping();
    }

    /// <summary>Whether it waits for the user's OK. Until then, nobody is told that the user has seen it.</summary>
    [ObservableProperty]
    public partial bool IsRequest { get; set; }

    /// <summary>The user has sent something.</summary>
    public event Action? Sent;

    /// <summary>The user looks for this message, which is in <see cref="Rows"/> now.</summary>
    public event Action<RowPlace>? Found;

    [ObservableProperty]
    public partial ChatThread Thread { get; private set; }

    public ObservableCollection<RowPlace> Rows { get; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial bool HasOlder { get; private set; }

    /// <summary>Whether these are old messages and the newest ones are not among them.</summary>
    [ObservableProperty]
    public partial bool IsPast { get; private set; }

    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    /// <summary>Who is typing right now, such as "typing…", or empty.</summary>
    [ObservableProperty]
    public partial string Typing { get; private set; } = "";

    /// <summary>The look that everyone sees here, or one that the user tries out. Null for the app's own.</summary>
    [ObservableProperty]
    public partial ChatTheme? Theme { get; private set; }

    /// <summary>What the user has typed but not sent.</summary>
    [ObservableProperty]
    public partial string Draft { get; set; } = "";

    /// <summary>The message the user is answering, or null.</summary>
    [ObservableProperty]
    public partial ChatMessage? ReplyingTo { get; set; }

    /// <summary>The user's own message that they are changing, or null.</summary>
    [ObservableProperty]
    public partial ChatMessage? Editing { get; set; }

    /// <summary>Whether someone looks at the conversation. Only then are messages marked as read.</summary>
    public bool IsWatched
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            if (value)
            {
                _timer.Start();
                _ = ReadNewAsync();
            }
            else
            {
                _timer.Stop();
                ForgetTyping();
            }
        }
    }

    /// <summary>Instagram has told that something is new here. A new message is there at once, and reading the conversation only confirms it.</summary>
    public void OnNews(IReadOnlyList<ChatMessage> messages)
    {
        // Before the first read, and among old messages, others would be missing in front of it.
        if (_isRead && !IsPast && messages.Count > 0)
        {
            foreach (var message in messages.Where(message => !_messages.ContainsKey((message.SentAt, message.Id))).Select(WithOwner))
            {
                Welcome(message);
                Keep([message]);
                _heard.Add(message.Id);
            }

            Show();
        }

        if (IsWatched)
        {
            _hasNews = true;
            ReadNews();
        }
    }

    private void ReadNews()
    {
        // The user's own message is news too, and is read anyway once it was sent.
        if (_hasNews && !_isReading && _posting == 0)
        {
            _ = ReadNewAsync();
        }
    }

    private ChatMessage WithOwner(ChatMessage message) => message with
    {
        IsOwn = message.SenderId == Thread.OwnId,
        Answered = message.Answered is { } answered ? WithOwner(answered) : null,
    };

    private void Welcome(ChatMessage message)
    {
        if (!message.IsOwn)
        {
            // This is what they were typing.
            ForgetTyping();
        }

        // A new theme leaves a notice.
        _isThemeRead &= !message.IsNotice;
    }

    /// <summary>Instagram has told that someone started or stopped typing here.</summary>
    public void OnTyping(TypingSign sign)
    {
        if (sign.IsTyping)
        {
            _typing.Add(sign.UserId);
        }
        else
        {
            _typing.Remove(sign.UserId);
        }

        _typingTimer.Stop();
        _typingTimer.Start();
        Typing = ChatParser.DescribeTyping([.. Thread.People.Where(person => _typing.Contains(person.Id)).Select(person => person.Username)], Thread.IsGroup);
    }

    private void ForgetTyping()
    {
        _typingTimer.Stop();
        _typing.Clear();
        Typing = "";
    }

    /// <summary>Lets the other person see that the user is typing, like Instagram's website. It does not tell groups either.</summary>
    public async void TellTyping(bool isTyping)
    {
        var hasTold = DateTimeOffset.Now - _toldTypingAt < BetweenTellings;
        if (hasTold == isTyping || Thread.IsGroup || Thread.People.Count == 0 || IsRequest)
        {
            return;
        }

        _toldTypingAt = isTyping ? DateTimeOffset.Now : default;
        try
        {
            await _chats.TellTypingAsync(Thread, isTyping);
        }
        catch (InstagramException)
        {
            // The message itself matters, not this.
        }
    }

    public async Task ReadNewAsync()
    {
        if (_isReading || IsPast)
        {
            return;
        }

        _isReading = true;
        _hasNews = false;
        IsLoading = !_isRead;
        try
        {
            var batch = await _chats.ReadThreadAsync(Thread.Id);
            if (IsPast)
            {
                return;
            }

            // Only the inbox says whether it is pinned.
            Thread = batch.Thread is { } read ? read with { IsPinned = Thread.IsPinned } : Thread;

            // After a long pause there can be more new messages than one answer holds. Then the ones between would be missing.
            if (_isRead && batch.Next is not null && !batch.Messages.Any(message => _messages.ContainsKey((message.SentAt, message.Id)) && !_heard.Contains(message.Id)))
            {
                _messages.Clear();
                _isRead = false;
            }

            // What came while this was on its way may be missing here, so that is read once more.
            _hasNews |= !_heard.IsSubsetOf(batch.Messages.Select(message => message.Id));

            // Whatever else is missing between the oldest and newest of these was taken back.
            if (batch.Messages is [var first, ..])
            {
                foreach (var gone in _messages.Where(pair => pair.Value.SentAt >= first.SentAt && !_heard.Contains(pair.Key.Id)).Select(pair => pair.Key).ToArray())
                {
                    _messages.Remove(gone);
                }
            }

            if (batch.Messages is [.., var last] && !_messages.ContainsKey((last.SentAt, last.Id)))
            {
                Welcome(last);
            }

            Keep(batch.Messages);
            _heard.Clear();
            if (!_isRead)
            {
                _isRead = true;
                _next = batch.Next;
                HasOlder = _next is not null;
            }

            Error = "";
            Show();
            _ = _isThemeRead ? null : ReadThemesAsync();
            _ = MarkReadAsync();
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            Trace.TraceWarning($"A conversation could not be loaded: {ex.GetType().Name}");
            Error = _isRead ? "" : "This conversation could not be loaded.";
        }
        finally
        {
            _isReading = false;
            IsLoading = false;
            ReadNews();
        }
    }

    /// <summary>Reads the look of the conversation.</summary>
    /// <returns>The themes that the user can choose. None if that did not work.</returns>
    public async Task<IReadOnlyList<ChatThemeOffer>> ReadThemesAsync()
    {
        _isThemeRead = true;
        try
        {
            (_theme, var offers) = await _chats.ReadThemesAsync(Thread);
            Theme = _isTryingTheme ? Theme : _theme;
            return offers;
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            Trace.TraceWarning($"The theme of a conversation could not be read: {ex.GetType().Name}");
            return [];
        }
    }

    /// <summary>Shows a theme to the user only, until they choose it or stop.</summary>
    /// <param name="theme">Null for the app's own look.</param>
    public void TryTheme(ChatTheme? theme, bool isOn)
    {
        _isTryingTheme = isOn;
        Theme = isOn ? theme : _theme;
    }

    /// <summary>Shows the theme that is tried out to everyone.</summary>
    /// <returns>Whether that worked.</returns>
    public async Task<bool> SetThemeAsync(ChatThemeOffer offer)
    {
        var (before, theme) = (_theme, Theme);
        _theme = theme;
        try
        {
            await _chats.SetThemeAsync(Thread, offer);
            Sent?.Invoke();
            return true;
        }
        catch (InstagramException)
        {
            _theme = before;
            TryTheme(null, isOn: false);
            _actions.Report("The theme could not be changed.");
            return false;
        }
    }

    public async Task ReadOlderAsync()
    {
        if (IsLoading || _next is not { } next)
        {
            return;
        }

        IsLoading = true;
        var messages = _messages;
        try
        {
            var batch = await _chats.ReadOlderMessagesAsync(Thread, next);
            if (messages != _messages)
            {
                return;
            }

            var before = _messages.Count;
            Keep(batch.Messages);
            _next = batch.Next == next || _messages.Count == before ? null : batch.Next;
            HasOlder = _next is not null;
            Show();
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            _actions.Report("Older messages could not be loaded.");
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Goes on towards today from the old messages that are shown.</summary>
    public async Task ReadNewerAsync()
    {
        if (IsLoading || !IsPast)
        {
            return;
        }

        IsLoading = true;
        var messages = _messages;
        try
        {
            var batch = await _chats.ReadFromAsync(Thread, _messages.Values.Last().Id);
            if (messages != _messages)
            {
                return;
            }

            Keep(batch.Messages);
            if (batch.Next is null)
            {
                // They have reached the newest ones.
                _newest = null;
                IsPast = false;
            }

            Show();
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            _actions.Report("Newer messages could not be loaded.");
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Shows a message, however old it is, with those around it.</summary>
    public async Task GoToAsync(string messageId)
    {
        bool IsMissing() => _messages.Values.All(message => message.Id != messageId);
        while (_isReading && IsMissing())
        {
            await Task.Delay(50);
        }

        if (IsMissing())
        {
            IsLoading = true;
            try
            {
                var (from, before) = (_chats.ReadFromAsync(Thread, messageId), _chats.ReadBeforeAsync(Thread, messageId));
                await Task.WhenAll(from, before);
                _newest ??= (_messages, _next);
                _messages = [];
                Keep([.. (await before).Messages, .. (await from).Messages]);
                _next = (await before).Next;
                HasOlder = _next is not null;
                IsPast = (await from).Next is not null;
                _newest = IsPast ? _newest : null;
                Error = "";
                Show();
            }
            catch (Exception ex) when (ex is InstagramException or JsonException)
            {
                Trace.TraceWarning($"An old message could not be loaded: {ex.GetType().Name}");
            }
            finally
            {
                IsLoading = false;
            }
        }

        if (Rows.FirstOrDefault(row => row.Item.Message.Id == messageId) is { } row)
        {
            Found?.Invoke(row);
        }
        else
        {
            _actions.Report("This message could not be shown.");
        }
    }

    /// <summary>Leaves the old messages.</summary>
    public void ShowNewest()
    {
        if (_newest is not { } newest)
        {
            return;
        }

        (_messages, _next) = newest;
        _newest = null;
        HasOlder = _next is not null;
        IsPast = false;
        Show();
        _ = ReadNewAsync();
    }

    /// <summary>Sends words, or saves the message that is being changed.</summary>
    public Task SendAsync(string text)
    {
        if (Editing is { } edited)
        {
            Editing = null;
            return ChangeAsync(edited, edited with { Text = text, IsEdited = true }, () => _chats.EditAsync(Thread, edited.Id, text), "This message could not be changed.");
        }

        // The message ends the typing at the other end.
        _toldTypingAt = default;
        var answered = ReplyingTo;
        ReplyingTo = null;
        return SendAsync(
            NewMessage(text, [], answered),
            () => SendTextAsync(text, answered?.Id));
    }

    private Task SendTextAsync(string text, string? answeredId) => PostAsync(() => _chats.SendTextAsync(
        new Recipient("", Thread.Id, "", "", null), text, answeredId, mentions: Thread.IsGroup && Mentions.In(text, Thread.People) is { Count: > 0 } mentions ? mentions : null));

    /// <summary>Sends words from outside the conversation. Whoever answers has read what they answer.</summary>
    /// <returns>Whether they were sent.</returns>
    public async Task<bool> AnswerAsync(string text)
    {
        _isAnswering = true;
        var message = NewMessage(text, [], null);
        await SendAsync(message, () => SendTextAsync(text, null));
        _isAnswering = false;
        return !_waiting.Any(waiting => waiting.Message == message && waiting.HasFailed);
    }

    public Task SendGifAsync(Gif gif) => AnswerWithAsync(
        new Attachment(AttachmentKind.Gif, null, gif.Video, gif.Ratio, gif.Description) { Forward = new Forward(ForwardKind.Gif, gif.Id) }, answeredId => _chats.SendGifAsync(Thread, gif, answeredId));

    public Task SendStickerAsync(Sticker sticker) => AnswerWithAsync(
        new Attachment(AttachmentKind.Sticker, sticker.Picture, null, sticker.Ratio, sticker.Description) { Forward = sticker.Kind == StickerKind.Giphy ? new Forward(ForwardKind.Sticker, sticker.Id) : null },
        answeredId => _chats.SendStickerAsync(Thread, sticker, answeredId));

    /// <summary>Instagram cannot answer a message with a song.</summary>
    public Task SendSongAsync(Song song) => SendAsync(
        NewMessage("", [new Attachment(AttachmentKind.Song, song.Cover, song.Sound, 1, song.Title, song.Artist)], null), () => PostAsync(() => _chats.SendSongAsync(Thread, song)));

    /// <summary>Sends a photo or video from this PC.</summary>
    public Task SendFileAsync(string file, bool isVideo) => SendUploadAsync(
        new Attachment(isVideo ? AttachmentKind.Video : AttachmentKind.Photo, isVideo ? null : new Uri(file), isVideo ? new Uri(file) : null, 1), () => _chats.UploadAsync(file));

    public Task SendVoiceAsync(string file, double seconds, IReadOnlyList<double> loudness) => SendUploadAsync(
        new Attachment(AttachmentKind.Voice, null, new Uri(file), 0, Seconds: seconds) { Loudness = loudness }, () => _chats.UploadVoiceAsync(file, loudness));

    /// <summary>Shows a change to the conversation itself at once.</summary>
    public void Change(ChatThread thread)
    {
        if (thread.IsUnread)
        {
            // Opening it reads it again, although the last message is a known one.
            _readUpTo = "";
        }

        Thread = thread with { PinnedMessages = Thread.PinnedMessages };
    }

    /// <summary>Tries a message again that could not be sent.</summary>
    public Task RetryAsync(ChatMessage message) => _waiting.FirstOrDefault(waiting => waiting.Message.Id == message.Id) is { } failed ? SendAsync(failed) : Task.CompletedTask;

    /// <summary>Forgets a message that could not be sent.</summary>
    public void Forget(ChatMessage message)
    {
        _waiting.RemoveAll(waiting => waiting.Message.Id == message.Id);
        Show();
    }

    /// <summary>Leaves an emoji on a message, or takes it away if it is the same one.</summary>
    public Task ReactAsync(ChatMessage message, string emoji)
    {
        var isOn = message.OwnReaction != emoji;
        var others = message.Reactions.Where(reaction => reaction.SenderId != Thread.OwnId);
        return ChangeAsync(
            message,
            message with { OwnReaction = isOn ? emoji : "", Reactions = [.. others, .. isOn ? [new Reaction(Thread.OwnId, emoji)] : Array.Empty<Reaction>()] },
            () => _chats.ReactAsync(Thread, message.Id, emoji, isOn),
            "Your reaction could not be sent.");
    }

    /// <summary>Pins a message for everyone, in place of the oldest one if there is no room, or unpins it.</summary>
    public async Task PinAsync(ChatMessage message, bool isOn)
    {
        var before = Thread.PinnedMessages;
        var others = before.Where(pinned => pinned.Id != message.Id);
        Thread = Thread with { PinnedMessages = isOn ? [new(message.Id, message.Summary), .. others.Take(MostPinned - 1)] : [.. others] };
        try
        {
            await PostAsync(() => _chats.PinMessageAsync(Thread, message.Id, isOn, before.Count >= MostPinned));
        }
        catch (InstagramException)
        {
            Thread = Thread with { PinnedMessages = before };
            _actions.Report($"This message could not be {(isOn ? "pinned" : "unpinned")}.");
        }

        ReadNews();
    }

    public async Task UnsendAsync(ChatMessage message)
    {
        var (key, messages) = ((message.SentAt, message.Id), _messages);
        messages.Remove(key);
        Show();
        try
        {
            await _chats.UnsendAsync(Thread, message.Id);
            Sent?.Invoke();
        }
        catch (InstagramException)
        {
            messages[key] = message;
            Show();
            _actions.Report("This message could not be taken back.");
        }
    }

    private async Task ChangeAsync(ChatMessage before, ChatMessage after, Func<Task> send, string problem)
    {
        var (key, messages) = ((before.SentAt, before.Id), _messages);
        messages[key] = after;
        Show();
        try
        {
            await send();
        }
        catch (InstagramException)
        {
            messages[key] = before;
            Show();
            _actions.Report(problem);
        }
    }

    private Task AnswerWithAsync(Attachment attachment, Func<string?, Task> send)
    {
        var answered = ReplyingTo;
        ReplyingTo = null;
        return SendAsync(NewMessage("", [attachment], answered), () => PostAsync(() => send(answered?.Id)));
    }

    private Task SendUploadAsync(Attachment attachment, Func<Task<string>> upload)
    {
        var answered = ReplyingTo;
        ReplyingTo = null;
        return SendAsync(NewMessage("", [attachment], answered), async () =>
        {
            var id = await upload();
            await PostAsync(() => _chats.SendFileAsync(Thread, id, answered?.Id));
        });
    }

    private Task SendAsync(ChatMessage message, Func<Task> send)
    {
        ShowNewest();
        var waiting = new Waiting(message, send, [.. _messages.Values.Select(known => known.Id)]);
        _waiting.Add(waiting);
        return SendAsync(waiting);
    }

    private async Task SendAsync(Waiting waiting)
    {
        waiting.HasFailed = false;
        Show();
        _ = SayIfSlowAsync(waiting);
        try
        {
            await waiting.Send();

            // Instagram has it, so the user need not wait until the real message was read.
            waiting.IsSent = true;
            Show();
            // It still works on a long voice message or a video before the conversation has it. Until then, this one stays.
            for (var seconds = 1; ; seconds++)
            {
                while (_isReading)
                {
                    await Task.Delay(50);
                }

                await ReadNewAsync();
                if (_replaced.ContainsValue(waiting.Message.Id))
                {
                    _waiting.Remove(waiting);
                    break;
                }

                if (seconds > MostTries)
                {
                    // The real one takes its place whenever it comes.
                    break;
                }

                await Task.Delay(TimeSpan.FromSeconds(seconds));
            }

            Show();
            Sent?.Invoke();
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            // Only the answer was lost if Instagram has told about the message.
            waiting.HasFailed = !_replaced.ContainsValue(waiting.Message.Id);
            _ = waiting.HasFailed || _waiting.Remove(waiting);
            Show();
            ReadNews();
        }
    }

    private async Task SayIfSlowAsync(Waiting waiting)
    {
        await Task.Delay(SlowSending);
        waiting.IsSlow = true;
        Show();
    }

    private async Task PostAsync(Func<Task> post)
    {
        _posting++;
        try
        {
            await post();
        }
        finally
        {
            _posting--;
        }
    }

    private async Task MarkReadAsync()
    {
        if (!(IsWatched || _isAnswering) || IsRequest || _messages.Count == 0 || (_messages.Values.LastOrDefault(message => !message.IsOwn) ?? _messages.Values.Last()) is not { } last || last.Id == _readUpTo || !Thread.IsUnread)
        {
            return;
        }

        _readUpTo = last.Id;
        try
        {
            await _chats.MarkReadAsync(Thread, last.Id);
            Sent?.Invoke();
        }
        catch (InstagramException)
        {
            Trace.TraceWarning("A conversation could not be marked as read.");
        }
    }

    private void Keep(IEnumerable<ChatMessage> messages)
    {
        foreach (var message in messages)
        {
            _messages[(message.SentAt, message.Id)] = message;
        }
    }

    private void Show()
    {
        // A real message takes the place of the one that waited for it, in the same moment.
        foreach (var waiting in _waiting.Where(waiting => !waiting.HasFailed && !_replaced.ContainsValue(waiting.Message.Id)))
        {
            // Instagram may have changed the words a little.
            if (_messages.Values.FirstOrDefault(message => message.IsOwn && !waiting.Known.Contains(message.Id) && !_replaced.ContainsKey(message.Id)
                && (message.Text == waiting.Message.Text || (waiting.IsSent && _waiting.All(other => other.Message.Text != message.Text)))) is { } real)
            {
                _replaced[real.Id] = waiting.Message.Id;
            }
        }

        ChatMessage[] messages = [.. _messages.Values, .. _waiting.Where(waiting => !IsPast && !_replaced.ContainsValue(waiting.Message.Id)).Select(waiting => waiting.Message)];
        var lastOwn = messages.LastOrDefault(message => message.IsOwn && !message.IsNotice);

        // In a group, each picture stands where its person has stopped reading. Below their own message, it would say nothing new.
        var readers = (Thread.IsGroup && !IsPast ? Thread.People : [])
            .Where(person => Thread.Reads.ContainsKey(person.ContactId))
            .Select(person => (Person: person, Last: messages.LastOrDefault(message => !message.IsNotice && message.SentAt <= Thread.Reads[person.ContactId])))
            .Where(read => read.Last is not null && read.Last.SenderId != read.Person.ContactId)
            .ToLookup(read => read.Last!.Id, read => read.Person);
        List<ChatRow> rows = [];
        for (var i = 0; i < messages.Length; i++)
        {
            var (before, message, after) = (i > 0 ? messages[i - 1] : null, messages[i], i < messages.Length - 1 ? messages[i + 1] : null);
            var hasPause = before is null || message.SentAt - before.SentAt > Pause;
            var isFirst = hasPause || before!.SenderId != message.SenderId || before.IsNotice;
            var isLast = after is null || after.SenderId != message.SenderId || after.IsNotice || after.SentAt - message.SentAt > Pause;
            var waiting = _waiting.FirstOrDefault(other => other.Message == message);
            var status = waiting switch
            {
                { HasFailed: true } => "Not sent",
                { IsSent: false, IsSlow: true } => "Sending…",
                not null => "",
                _ when !Thread.IsGroup && message == lastOwn && ReferenceEquals(message, messages[^1]) && !IsPast && Thread.ReadUntil >= message.SentAt => "Seen",
                _ when message.IsEdited => "Edited",
                _ => "",
            };
            rows.Add(new ChatRow(
                message, hasPause ? When(message.SentAt) : "", isFirst, isLast, isFirst && Thread.IsGroup && !message.IsOwn && !message.IsNotice, status, [.. readers[message.Id]], waiting is not null, waiting is { IsSent: false, HasFailed: false } && (waiting.IsSlow || waiting.HasFile), waiting?.HasFailed == true));
        }

        rows.MergeInto(Rows, row => new RowPlace(row), row => _replaced.GetValueOrDefault(row.Message.Id, row.Message.Id), row => row.Look);
    }

    private static string When(DateTimeOffset at)
    {
        var local = at.ToLocalTime();
        return (DateTimeOffset.Now.Date - local.Date).TotalDays switch
        {
            <= 0 => $"{local:t}",
            <= 1 => $"Yesterday {local:t}",
            < 7 => $"{local:dddd} {local:t}",
            _ => $"{local:d MMMM yyyy}, {local:t}",
        };
    }

    private ChatMessage NewMessage(string text, IReadOnlyList<Attachment> attachments, ChatMessage? answered) => new(
        $"waiting {Guid.NewGuid()}", Thread.OwnId, "", null, IsOwn: true, IsNotice: false, text, DateTimeOffset.Now, attachments,
        answered, [], "");

    /// <param name="known">The messages that were there before it.</param>
    private sealed class Waiting(ChatMessage message, Func<Task> send, HashSet<string> known)
    {
        public ChatMessage Message => message;

        public Func<Task> Send => send;

        public HashSet<string> Known => known;

        /// <summary>Whether it has a file from this PC, which takes longer than words.</summary>
        public bool HasFile { get; } = message.Attachments.Any(attachment => (attachment.Address ?? attachment.Preview)?.IsFile == true);

        public bool IsSlow { get; set; }

        public bool HasFailed { get; set; }

        public bool IsSent { get; set; }
    }
}
