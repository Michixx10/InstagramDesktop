using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Xaml;

namespace InstagramDesktop.App.Services;

/// <summary>A message as one line of the conversation.</summary>
/// <param name="Time">Stands above it after a pause, otherwise empty.</param>
/// <param name="IsFirst">The first of several messages that one person sent in a row.</param>
/// <param name="Status">Stands below it, such as "Seen", or is empty.</param>
public sealed record ChatRow(ChatMessage Message, string Time, bool IsFirst, bool IsLast, bool ShowsName, string Status, bool IsWaiting = false, bool HasFailed = false)
{
    /// <summary>What the user sees of it, to tell whether it changed.</summary>
    public string Look =>
        $"{Message.Text}|{Message.IsEdited}|{string.Concat(Message.Reactions)}|{Message.OwnReaction}|{Message.Attachments.Count}|{Time}|{IsFirst}|{IsLast}|{ShowsName}|{Status}|{IsWaiting}|{HasFailed}";
}

/// <summary>One conversation. It keeps itself fresh while someone looks at it. Use this class on the UI thread only.</summary>
public sealed partial class ChatFeed : ObservableObject
{
    // The website is told about new messages. The app asks for them instead.
    // shortcut: a message can take this long to appear, listen to the website's own connection if that is too slow.
    private static readonly TimeSpan BetweenReads = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Pause = TimeSpan.FromHours(1);

    private readonly Chats _chats;
    private readonly PostActions _actions;
    private readonly DispatcherTimer _timer = new() { Interval = BetweenReads };
    private readonly List<Waiting> _waiting = [];
    private SortedDictionary<(DateTimeOffset At, string Id), ChatMessage> _messages = [];
    private string? _next;

    // The newest messages, while the user looks at old ones that are not connected to them.
    private (SortedDictionary<(DateTimeOffset At, string Id), ChatMessage> Messages, string? Next)? _newest;
    private string _readUpTo = "";
    private bool _isReading;
    private bool _isRead;
    private bool _isAnswering;

    public ChatFeed(Chats chats, PostActions actions, ChatThread thread)
    {
        _chats = chats;
        _actions = actions;
        Thread = thread;
        _timer.Tick += (_, _) => _ = ReadNewAsync();
    }

    /// <summary>Whether it waits for the user's OK. Until then, nobody is told that the user has seen it.</summary>
    [ObservableProperty]
    public partial bool IsRequest { get; set; }

    /// <summary>The user has sent something.</summary>
    public event Action? Sent;

    /// <summary>The user looks for this message, which is in <see cref="Rows"/> now.</summary>
    public event Action<ChatRow>? Found;

    [ObservableProperty]
    public partial ChatThread Thread { get; private set; }

    public ObservableCollection<ChatRow> Rows { get; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial bool HasOlder { get; private set; }

    /// <summary>Whether these are old messages and the newest ones are not among them.</summary>
    [ObservableProperty]
    public partial bool IsPast { get; private set; }

    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    /// <summary>What the user has typed but not sent.</summary>
    public string Draft { get; set; } = "";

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
            }
        }
    }

    public async Task ReadNewAsync()
    {
        if (_isReading || IsPast)
        {
            return;
        }

        _isReading = true;
        IsLoading = !_isRead;
        try
        {
            var batch = await _chats.ReadThreadAsync(Thread.Id);
            if (IsPast)
            {
                return;
            }

            Thread = batch.Thread ?? Thread;

            // After a long pause there can be more new messages than one answer holds. Then the ones between would be missing.
            if (_isRead && batch.Next is not null && !batch.Messages.Any(message => _messages.ContainsKey((message.SentAt, message.Id))))
            {
                _messages.Clear();
                _isRead = false;
            }

            // Whatever is missing between the oldest and newest of these was taken back.
            if (batch.Messages is [var first, ..])
            {
                foreach (var gone in _messages.Where(pair => pair.Value.SentAt >= first.SentAt).Select(pair => pair.Key).ToArray())
                {
                    _messages.Remove(gone);
                }
            }

            Keep(batch.Messages);
            if (!_isRead)
            {
                _isRead = true;
                _next = batch.Next;
                HasOlder = _next is not null;
            }

            Error = "";
            Show();
            await MarkReadAsync();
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
        while (_isReading)
        {
            await Task.Delay(50);
        }

        if (_messages.Values.All(message => message.Id != messageId))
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

        if (Rows.FirstOrDefault(row => row.Message.Id == messageId) is { } row)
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

        var answered = ReplyingTo;
        ReplyingTo = null;
        return SendAsync(
            NewMessage(text, [], answered),
            () => _chats.SendTextAsync(new Recipient("", Thread.Id, "", "", null), text, answered?.Id));
    }

    /// <summary>Sends words from outside the conversation. Whoever answers has read what they answer.</summary>
    /// <returns>Whether they were sent.</returns>
    public async Task<bool> AnswerAsync(string text)
    {
        _isAnswering = true;
        var message = NewMessage(text, [], null);
        await SendAsync(message, () => _chats.SendTextAsync(new Recipient("", Thread.Id, "", "", null), text, null));
        _isAnswering = false;
        return !_waiting.Any(waiting => waiting.Message == message);
    }

    public Task SendGifAsync(Gif gif) => AnswerWithAsync(
        new Attachment(AttachmentKind.Video, null, gif.Video, gif.Ratio, gif.Description), answeredId => _chats.SendGifAsync(Thread, gif, answeredId));

    public Task SendStickerAsync(Sticker sticker) => AnswerWithAsync(
        new Attachment(AttachmentKind.Sticker, sticker.Picture, null, sticker.Ratio, sticker.Description), answeredId => _chats.SendStickerAsync(Thread, sticker, answeredId));

    /// <summary>Instagram cannot answer a message with a song.</summary>
    public Task SendSongAsync(Song song) => SendAsync(
        NewMessage("", [new Attachment(AttachmentKind.Song, song.Cover, song.Sound, 1, song.Title, song.Artist)], null), () => _chats.SendSongAsync(Thread, song));

    /// <summary>Sends a photo or video from this PC.</summary>
    public Task SendFileAsync(string file, bool isVideo) => SendAsync(
        NewMessage("", [new Attachment(isVideo ? AttachmentKind.Video : AttachmentKind.Photo, isVideo ? null : new Uri(file), isVideo ? new Uri(file) : null, 1)], null),
        async () => await _chats.SendFileAsync(Thread, await _chats.UploadAsync(file)));

    public Task SendVoiceAsync(string file, double seconds, IReadOnlyList<double> loudness) => SendAsync(
        NewMessage("", [new Attachment(AttachmentKind.Voice, null, new Uri(file), 0, Seconds: seconds)], null),
        async () => await _chats.SendFileAsync(Thread, await _chats.UploadVoiceAsync(file, loudness)));

    /// <summary>Shows a change to the conversation itself at once.</summary>
    public void Change(ChatThread thread) => Thread = thread;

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
        var others = message.Reactions.Where(reaction => reaction != message.OwnReaction);
        return ChangeAsync(
            message,
            message with { OwnReaction = isOn ? emoji : "", Reactions = [.. others.Concat(isOn ? [emoji] : []).Distinct()] },
            () => _chats.ReactAsync(Thread, message.Id, emoji, isOn),
            "Your reaction could not be sent.");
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
        return SendAsync(NewMessage("", [attachment], answered), () => send(answered?.Id));
    }

    private Task SendAsync(ChatMessage message, Func<Task> send)
    {
        ShowNewest();
        var waiting = new Waiting(message, send);
        _waiting.Add(waiting);
        return SendAsync(waiting);
    }

    private async Task SendAsync(Waiting waiting)
    {
        waiting.HasFailed = false;
        Show();
        try
        {
            await waiting.Send();

            // The real message takes the place of this one in the same moment.
            waiting.IsSent = true;
            while (_isReading)
            {
                await Task.Delay(50);
            }

            await ReadNewAsync();
            _waiting.Remove(waiting);
            Show();
            Sent?.Invoke();
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            waiting.HasFailed = true;
            Show();
        }
    }

    private async Task MarkReadAsync()
    {
        if (!(IsWatched || _isAnswering) || IsRequest || _messages.Count == 0 || _messages.Values.LastOrDefault(message => !message.IsOwn) is not { } last || last.Id == _readUpTo || !Thread.IsUnread)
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
        // While the sent copy is still there, the real one waits.
        ChatMessage[] messages = [.. _messages.Values, .. _waiting.Where(waiting => !waiting.IsSent && !IsPast).Select(waiting => waiting.Message)];
        var lastOwn = messages.LastOrDefault(message => message.IsOwn && !message.IsNotice);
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
                not null => "Sending…",
                _ when message == lastOwn && ReferenceEquals(message, messages[^1]) && !IsPast && Thread.ReadUntil >= message.SentAt => "Seen",
                _ when message.IsEdited => "Edited",
                _ => "",
            };
            rows.Add(new ChatRow(
                message, hasPause ? When(message.SentAt) : "", isFirst, isLast, isFirst && Thread.IsGroup && !message.IsOwn && !message.IsNotice, status, waiting is not null, waiting?.HasFailed == true));
        }

        rows.MergeInto(Rows, row => row.Message.Id, row => row.Look);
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
        answered is null ? "" : answered.Text.Length > 0 ? answered.Text : "Attachment", [], "");

    private sealed class Waiting(ChatMessage message, Func<Task> send)
    {
        public ChatMessage Message => message;

        public Func<Task> Send => send;

        public bool HasFailed { get; set; }

        public bool IsSent { get; set; }
    }
}
