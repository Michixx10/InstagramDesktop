using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using ActivityKind = InstagramDesktop.Core.Models.ActivityKind;

namespace InstagramDesktop.App.Services;

/// <summary>Lets Windows say that someone has written, is calling, or did something with the user's posts, and takes the answer. While the user is in the app, that says it itself. Use this class on the UI thread only.</summary>
public sealed class Notifier(WebSession session, InboxFeed inbox, LiveChats live, ActivityFeed activity, SettingsStore settings)
{
    private const string Thread = "thread";
    private const string Reply = "reply";
    private const string Call = "call";
    private const string Path = "path";
    private const string Notifications = "/notifications/";

    // Without a live connection there is only the website's badge, which counts conversations, not messages.
    // So after the first message, the app looks for more of them itself for a while.
    private static readonly TimeSpan BetweenLooks = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Listening = TimeSpan.FromMinutes(10);

    // shortcut: a like can take this long to be told, because the website only counts them when it is asked.
    private static readonly TimeSpan BetweenCounts = TimeSpan.FromMinutes(5);

    private readonly HashSet<string> _told = [];
    private readonly DateTimeOffset _startedAt = DateTimeOffset.Now;
    private readonly DispatcherTimer _timer = new() { Interval = BetweenLooks };
    private readonly DispatcherTimer _activityTimer = new() { Interval = BetweenCounts };
    private DateTimeOffset _listensUntil;
    private MainWindow? _window;
    private int _unread;
    private bool _isInFront;

    // What the user sees in the app itself needs no notification.
    private bool IsWatched => _isInFront && _window!.AppWindow.IsVisible;

    public void Attach(MainWindow window)
    {
        _window = window;
        window.Activated += (_, e) => _isInFront = e.WindowActivationState != WindowActivationState.Deactivated;
        _timer.Tick += (_, _) => LookAgain();
        _activityTimer.Tick += (_, _) => _ = TellAboutActivityAsync();
        _activityTimer.Start();
        try
        {
            var manager = AppNotificationManager.Default;
            manager.NotificationInvoked += (_, e) => window.DispatcherQueue.TryEnqueue(() => OnInvoked(e));
            manager.Register();
            window.Closed += (_, _) => manager.Unregister();
        }
        catch (COMException ex)
        {
            Trace.TraceWarning($"Windows notifications are not available: {ex.HResult:X}");
            return;
        }

        session.PropertyChanged += OnSessionChanged;
        inbox.Refreshed += TellAboutMessages;

        // The press that has started the app is not reported above.
        if (AppInstance.GetCurrent().GetActivatedEventArgs() is { Kind: ExtendedActivationKind.AppNotification, Data: AppNotificationActivatedEventArgs pressed })
        {
            OnInvoked(pressed);
        }
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(WebSession.UnreadMessages):
                var hasMore = session.UnreadMessages > _unread;
                _unread = session.UnreadMessages;
                if (hasMore)
                {
                    _ = inbox.RefreshAsync();
                }

                break;
            case nameof(WebSession.Caller) when session.Caller.Length == 0:
                Remove(Call);
                break;
            case nameof(WebSession.Caller) when settings.Current.ShowsMessages && !IsWatched:
                // Without a button, Windows would hide it after a few seconds.
                Show(
                    new AppNotificationBuilder()
                        .SetScenario(AppNotificationScenario.IncomingCall)
                        .AddText(session.Caller)
                        .AddText("is calling you on Instagram")
                        .AddArgument(Call, "1")
                        .AddButton(new AppNotificationButton("Open").AddArgument(Call, "1")),
                    Call);
                break;
        }
    }

    private void LookAgain()
    {
        if (inbox.IsWatched || live.IsOn || DateTimeOffset.Now > _listensUntil)
        {
            _timer.Stop();
            return;
        }

        _ = inbox.LookAgainAsync();
    }

    private void TellAboutMessages()
    {
        // What came before the app started is not news.
        foreach (var thread in inbox.Threads.Where(thread => thread is { IsUnread: true, IsMuted: false, IsOwnLast: false } && thread.LastAt > _startedAt).Take(3).OrderBy(thread => thread.LastAt).ToArray())
        {
            if (_told.Add(thread.Id + thread.LastAt.ToUnixTimeMilliseconds()) && !(IsWatched && inbox.IsWatched) && settings.Current.ShowsMessages)
            {
                var words = settings.Current.ShowsWords && thread.Preview.Length > 0 ? thread.Preview : "New message";
                if (IsWatched)
                {
                    _window!.ShowMessage(thread, words);
                }
                else
                {
                    Show(About(thread, words), thread.Id);
                }

                _listensUntil = DateTimeOffset.Now + Listening;
                _timer.Start();
            }
        }
    }

    private async Task TellAboutActivityAsync()
    {
        foreach (var item in (await activity.LookForNewAsync()).Where(item => item.At > _startedAt && settings.Current.Shows(item.Kind)).Take(3))
        {
            if (_told.Add(item.Id + item.At.ToUnixTimeMilliseconds()) && !IsWatched)
            {
                Show(await AboutAsync(item, settings.Current.ShowsWords), item.Id);
            }
        }
    }

    private static async Task<AppNotificationBuilder> AboutAsync(ActivityItem item, bool showsWords)
    {
        // Such as "friend mentioned you in a comment: hello".
        var (end, title) = (item.Kind == ActivityKind.Comment ? item.Text.IndexOf(": ", StringComparison.Ordinal) : -1, item.Text);
        var notification = new AppNotificationBuilder().AddArgument(Path, item.Kind == ActivityKind.FollowRequest || item.Path.Length == 0 ? Notifications : item.Path);
        notification.AddText(end < 0 ? title : title[..end]);
        if (end >= 0 && showsWords)
        {
            notification.AddText(title[(end + 2)..]);
        }

        try
        {
            if (item.Avatar is { } face)
            {
                notification.SetAppLogoOverride(new Uri(await MediaSaver.DownloadAsync(face, FilePicker.NewFile(""))), AppNotificationImageCrop.Circle);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            // The words are enough.
        }

        return notification;
    }

    private static AppNotificationBuilder About(ChatThread thread, string words) => new AppNotificationBuilder()
        .AddText(thread.Title)
        .AddText(words)
        .AddArgument(Thread, thread.Id)
        .AddTextBox(Reply, "Message…", "")
        .AddButton(new AppNotificationButton("Send").AddArgument(Thread, thread.Id).AddArgument(Reply, "1").SetInputId(Reply));

    /// <param name="tag">A newer one with the same tag takes its place.</param>
    private static void Show(AppNotificationBuilder notification, string tag)
    {
        try
        {
            AppNotificationManager.Default.Show(notification.SetTag(tag).BuildNotification());
        }
        catch (COMException ex)
        {
            Trace.TraceWarning($"A Windows notification could not be shown: {ex.HResult:X}");
        }
    }

    private static async void Remove(string tag)
    {
        try
        {
            await AppNotificationManager.Default.RemoveByTagAsync(tag);
        }
        catch (COMException ex)
        {
            Trace.TraceWarning($"A Windows notification could not be removed: {ex.HResult:X}");
        }
    }

    private async void OnInvoked(AppNotificationActivatedEventArgs pressed)
    {
        var id = pressed.Arguments.TryGetValue(Thread, out var thread) ? thread : "";
        if (pressed.Arguments.ContainsKey(Reply) && pressed.UserInput.TryGetValue(Reply, out var words) && !string.IsNullOrWhiteSpace(words))
        {
            if (await inbox.AnswerAsync(id, words.Trim()) is { } problem)
            {
                Show(new AppNotificationBuilder().AddText(problem).AddText(words).AddArgument(Thread, id), id);
            }

            return;
        }

        _window!.Restore();
        if (id.Length > 0)
        {
            _window.OpenChat(id);
        }
        else if (pressed.Arguments.TryGetValue(Path, out var path))
        {
            _window.Open(path);
        }
    }
}
