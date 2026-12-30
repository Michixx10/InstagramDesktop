using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Core.Integration;
using InstagramDesktop.Core.Interfaces;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.System;

namespace InstagramDesktop.App.Services;

/// <summary>
/// The Instagram session. It lives in one WebView2 whose profile Windows encrypts for this user.
/// The user signs in on Instagram's own page. Use this class on the UI thread only.
/// </summary>
public sealed partial class WebSession : ObservableObject, IInstagramAdapter
{
    private static readonly string[] WebFeatures = ["home_feed", "stories", "interactions", "profiles", "explore", "search", "reels", "messages", "notes", "calls", "notifications", "uploads", "live"];

    private static readonly TimeSpan BetweenTries = TimeSpan.FromSeconds(5);

    private readonly DispatcherTimer _badgeTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private CoreWebView2? _web;

    // The data that the home page was delivered with.
    private readonly TaskCompletionSource<string?> _firstPage = new();
    private bool _isFirstPageTaken;

    // A page is there, or never will be. Pages from the last visit can ask for something before that, and without a connection it starts again.
    private TaskCompletionSource _ready = new();

    // The page that is loading or was loaded last, and whether there is only an empty page instead of it.
    private ulong _navigation;
    private bool _isErrorPage;

    /// <summary>Grows whenever the app opens a page, so a waiting task can tell that the user moved on.</summary>
    public int OpenCount { get; private set; }

    /// <summary>Whether the user is looking at the website, so nothing else may move it.</summary>
    public bool IsOnScreen { get; set; }

    /// <summary>The part of Windows that shows websites: its version, and when Microsoft made it. Null if there is none, or if Windows does not say.</summary>
    public (string Version, DateTime BuiltAt)? Browser
    {
        get
        {
            try
            {
                using var browser = _web is null ? null : Process.GetProcessById((int)_web.BrowserProcessId);
                return browser is null ? null : (_web!.Environment.BrowserVersionString, File.GetLastWriteTime(browser.MainModule!.FileName));
            }
            catch (Exception ex) when (ex is Win32Exception or ArgumentException or InvalidOperationException or COMException)
            {
                return null;
            }
        }
    }

    private readonly SemaphoreSlim _taking = new(1);

    // The page normally needs about 100 MB. If it ever keeps far more, it starts again before Windows runs out of memory.
    private const long MostMemory = 1_500_000_000;
    private static readonly TimeSpan BetweenFreshPages = TimeSpan.FromMinutes(2);
    private DateTimeOffset _freshAt;
    private int _uploads;

    // The value of OpenCount while that open is only passing through the home page.
    private int _passingHome = -1;

    [ObservableProperty]
    public partial SessionState State { get; private set; } = SessionState.Starting;

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    /// <summary>Why the page could not be shown, otherwise empty.</summary>
    [ObservableProperty]
    public partial string LoadError { get; private set; } = "";

    /// <summary>Whether Instagram could not be reached. The app goes on trying.</summary>
    [ObservableProperty]
    public partial bool IsOffline { get; private set; }

    [ObservableProperty]
    public partial int UnreadMessages { get; private set; }

    [ObservableProperty]
    public partial bool HasNewNotifications { get; private set; }

    /// <summary>Who is calling right now, otherwise empty.</summary>
    [ObservableProperty]
    public partial string Caller { get; private set; } = "";

    /// <summary>The path of the page on screen, for example <c>/explore/</c>.</summary>
    [ObservableProperty]
    public partial string CurrentPath { get; private set; } = "";

    public bool IsMuted
    {
        get;
        set
        {
            field = value;
            _web?.IsMuted = value;
        }
    }

    public CoreWebView2PreferredColorScheme ColorScheme
    {
        get;
        set
        {
            field = value;
            _web?.Profile.PreferredColorScheme = value;
        }
    }

    public async Task AttachAsync(WebView2 view)
    {
        try
        {
            var environment = await CoreWebView2Environment.CreateWithOptionsAsync(
                string.Empty,
                AppPaths.WebProfile,
                new CoreWebView2EnvironmentOptions { ScrollBarStyle = CoreWebView2ScrollbarStyle.FluentOverlay });
            await view.EnsureCoreWebView2Async(environment);
        }
        catch (Exception ex)
        {
            Trace.TraceError($"The web view could not start: {ex}");
            State = SessionState.Unavailable;
            _ready.TrySetResult();
            return;
        }

        _web = view.CoreWebView2;
        _web.Profile.PreferredColorScheme = ColorScheme;
        _web.IsMuted = IsMuted;
        _web.Profile.IsPasswordAutosaveEnabled = false;
        _web.Profile.IsGeneralAutofillEnabled = false;
        _web.Settings.AreHostObjectsAllowed = false;
        _web.Settings.IsWebMessageEnabled = false;
        _web.Settings.IsStatusBarEnabled = false;
        _web.Settings.IsBuiltInErrorPageEnabled = false;
#if !DEBUG
        _web.Settings.AreDevToolsEnabled = false;
#endif
        _web.NavigationStarting += OnNavigationStarting;
        _web.ContentLoading += (_, args) => _isErrorPage = args.IsErrorPage;
        _web.DOMContentLoaded += async (_, _) =>
        {
            if (_isErrorPage)
            {
                return;
            }

            IsOffline = false;
            LoadError = "";
            IsLoading = false;
            _ready.TrySetResult();
            await ReadFirstPageAsync();
        };
        _web.NavigationCompleted += OnNavigationCompleted;
        _web.SourceChanged += async (_, _) =>
        {
            if (_passingHome != OpenCount)
            {
                CurrentPath = new Uri(_web.Source).AbsolutePath;
            }

            await UpdateStateAsync();
        };
        _web.NewWindowRequested += OnNewWindowRequested;
        _web.ProcessFailed += OnProcessFailed;
        _badgeTimer.Tick += async (_, _) => await ReadBadgesAsync();
        _badgeTimer.Start();
        await _web.AddScriptToExecuteOnDocumentCreatedAsync(InstagramPage.HideSidebar);
        await _web.AddScriptToExecuteOnDocumentCreatedAsync(InstagramPage.StreamOnlyOnScreen);
        await UpdateStateAsync();
        if (State == SessionState.SignedIn)
        {
            Navigate("/");
        }
    }

    public void SignIn()
    {
        State = SessionState.SigningIn;
        Navigate(InstagramSite.LoginPath);
    }

    /// <summary>Loads a page of instagram.com from scratch.</summary>
    public void Navigate(string path)
    {
        OpenCount++;
        LoadError = "";
        IsLoading = true;
        _web?.Navigate(InstagramSite.Origin + path);
    }

    /// <summary>Shows a page of instagram.com.</summary>
    /// <param name="target">A path, or one of the named targets in <see cref="InstagramPage"/>.</param>
    /// <returns>Whether the website moved there without loading from scratch.</returns>
    public async Task<bool> OpenAsync(string target)
    {
        var thisOpen = ++OpenCount;
        if (await PressAsync(target))
        {
            return true;
        }

        if (_web is null || thisOpen != OpenCount)
        {
            return false;
        }

        if (target.StartsWith('/'))
        {
            _web.Navigate(InstagramSite.Origin + target);
            return false;
        }

        // Named targets need the website's sidebar, so load a page that has it and wait for it to appear.
        _passingHome = thisOpen;
        _web.Navigate(InstagramSite.Origin + "/");
        for (var attempt = 0; attempt < 40; attempt++)
        {
            await Task.Delay(250);
            if (thisOpen != OpenCount)
            {
                return false;
            }

            if (await PressAsync(target))
            {
                _passingHome = -1;
                return false;
            }
        }

        _passingHome = -1;

        Trace.TraceWarning($"Instagram's page has no link for '{target}'. InstagramPage.cs may need an update.");
        return false;
    }

    /// <summary>Waits until a page of Instagram is there, however long the connection takes.</summary>
    public Task WaitForPageAsync() => _ready.Task;

    /// <summary>Runs a script that ends with a promise in the page, and returns the text it promises.</summary>
    /// <exception cref="InstagramException">The page is not there, or changed before the script was done.</exception>
    public async Task<string> EvaluateAsync(string script, TimeSpan? patience = null) =>
        ReadText(await AskPageAsync("Runtime.evaluate", new { expression = script, awaitPromise = true, returnByValue = true }, patience ?? TimeSpan.FromSeconds(40)));

    /// <summary>Hands files to the page like a file picker does, and runs a function on that picker.</summary>
    /// <param name="function">A JavaScript function that promises a text. Its <c>this</c> is the file input.</param>
    /// <exception cref="InstagramException">The page is not there, or changed before the function was done.</exception>
    public async Task<string> EvaluateWithFilesAsync(IReadOnlyList<string> files, string function)
    {
        var made = await AskPageAsync("Runtime.evaluate", new { expression = "Object.assign(document.createElement('input'), { type: 'file', multiple: true })" }, TimeSpan.FromSeconds(10));
        var objectId = made.GetProperty("result").GetProperty("objectId").GetString();
        await AskPageAsync("DOM.setFileInputFiles", new { files, objectId }, TimeSpan.FromSeconds(10));

        // A long video on a slow connection takes a while.
        return ReadText(await AskPageAsync("Runtime.callFunctionOn", new { functionDeclaration = function, objectId, awaitPromise = true, returnByValue = true }, TimeSpan.FromMinutes(20)));
    }

    private async Task<JsonElement> AskPageAsync(string method, object call, TimeSpan patience)
    {
        // Only uploads and sharing get this long.
        var isUpload = patience > TimeSpan.FromMinutes(1);
        _uploads += isUpload ? 1 : 0;
        try
        {
            await _ready.Task.WaitAsync(patience);
            if (_web is null)
            {
                throw new InstagramException("Instagram's page is not available.");
            }

            using var answer = JsonDocument.Parse(await _web.CallDevToolsProtocolMethodAsync(method, JsonSerializer.Serialize(call)).AsTask().WaitAsync(patience));
            return answer.RootElement.Clone();
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or TimeoutException or InvalidOperationException)
        {
            throw new InstagramException("Instagram's page changed before it could answer.");
        }
        finally
        {
            _uploads -= isUpload ? 1 : 0;
        }
    }

    private static string ReadText(JsonElement answer) => answer.TryGetProperty("result", out var result) && result.TryGetProperty("value", out var value)
        ? value.ToString()
        : throw new InstagramException("Instagram's page did not answer.");

    /// <summary>Makes the website load a part of its code by passing through a page that uses it. Returns whether it is there now.</summary>
    public async Task<bool> LoadPartAsync(string source, string name)
    {
        await _taking.WaitAsync();
        try
        {
            return (!IsOnScreen || !source.StartsWith('/')) && await EvaluateAsync(InstagramPage.LoadPart(source, name)) == "true";
        }
        finally
        {
            _taking.Release();
        }
    }

    /// <summary>Returns the data that the home page was delivered with, once. Null if there is none.</summary>
    public async Task<string?> TakeFirstPageAsync()
    {
        if (_isFirstPageTaken)
        {
            return null;
        }

        _isFirstPageTaken = true;
        await _ready.Task;
        var isDone = await Task.WhenAny(_firstPage.Task, Task.Delay(TimeSpan.FromSeconds(12))) == _firstPage.Task;
        return isDone ? await _firstPage.Task : null;
    }

    /// <summary>Takes the badge off Notifications until something new happens.</summary>
    public async Task ClearNotificationBadgeAsync()
    {
        await RunAsync(InstagramPage.ClearNotificationBadge);
        HasNewNotifications = false;
    }

    public void Retry()
    {
        LoadError = "";
        IsLoading = true;
        _web?.Reload();
    }

    /// <summary>The user wants to log out. When Instagram only ends the session by itself, just <see cref="State"/> changes.</summary>
    public event Action? LoggedOut;

    /// <summary>Removes the session and everything Instagram stored on this PC.</summary>
    public async Task SignOutAsync()
    {
        if (_web is null)
        {
            return;
        }

        LoggedOut?.Invoke();
        await _web.Profile.ClearBrowsingDataAsync();
        _web.Navigate("about:blank");
        await UpdateStateAsync();
    }

    public Task<IReadOnlyList<FeatureCapability>> GetCapabilitiesAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<FeatureCapability> capabilities = State == SessionState.SignedIn
            ? [.. WebFeatures.Select(feature => new FeatureCapability(feature, CapabilityStatus.WebView))]
            : [];
        return Task.FromResult(capabilities);
    }

    /// <summary>Returns "null" if there is no page to run it in.</summary>
    private async Task<string> RunAsync(string script)
    {
        try
        {
            return _web is null ? "null" : await _web.ExecuteScriptAsync(script);
        }
        catch (COMException ex)
        {
            // The app is closing, or the page's process has just ended.
            Trace.TraceWarning($"Instagram's page could not run a script: {ex.HResult:X}");
            return "null";
        }
    }

    private async Task<bool> PressAsync(string target) => await RunAsync(InstagramPage.Press(target)) == "true";

    private async Task ReadFirstPageAsync()
    {
        if (!_firstPage.Task.IsCompleted && CurrentPath == "/" && State == SessionState.SignedIn)
        {
            var parts = JsonSerializer.Deserialize<string[]?>(await RunAsync(InstagramPage.ReadFeed)) ?? [];
            _firstPage.TrySetResult(parts.Length > 0 ? string.Join('\n', parts) : null);
        }
    }

    private async Task ReadBadgesAsync()
    {
        if (State != SessionState.SignedIn || _web is null)
        {
            UnreadMessages = 0;
            HasNewNotifications = false;
            return;
        }

        // Null while a page loads or has no sidebar, such as an open story. The last known badges stay.
        var badges = JsonSerializer.Deserialize<JsonElement[]?>(await RunAsync(InstagramPage.ReadBadges));
        if (badges is [var messages, var notifications])
        {
            UnreadMessages = messages.GetInt32();
            HasNewNotifications = notifications.GetBoolean();
        }

        Caller = JsonSerializer.Deserialize<string?>(await RunAsync(InstagramPage.ReadCaller)) ?? "";
        if (long.TryParse(await RunAsync(InstagramPage.ReadMemory), out var memory) && memory > MostMemory
            && !IsOnScreen && !IsLoading && _uploads == 0 && Caller.Length == 0 && DateTimeOffset.Now - _freshAt > BetweenFreshPages)
        {
            Trace.TraceWarning($"Instagram's hidden page kept {memory / 1_000_000} MB, so it is loaded again.");
            _freshAt = DateTimeOffset.Now;
            Navigate("/");
        }
    }

    /// <summary>Opens a call in a window of its own.</summary>
    public void Call(ChatThread thread, bool withVideo) => _ = OpenCallAsync(InstagramSite.Origin + InstagramSite.CallPath(thread.CallId, withVideo), null);

    /// <param name="request">Set if the website asked for the window, which it then controls.</param>
    private async Task OpenCallAsync(string address, CoreWebView2NewWindowRequestedEventArgs? request)
    {
        // The other end hears nothing of the app while they talk, and the user nothing of the feed.
        var window = new CallWindow();
        window.Activate();
        if (await window.AttachAsync(_web!.Environment) is not { } web)
        {
            return;
        }

        if (request is null)
        {
            web.Navigate(address);
        }
        else
        {
            request.NewWindow = web;
        }
    }

    private async Task UpdateStateAsync()
    {
        var web = _web!;
        try
        {
            var cookies = await web.CookieManager.GetCookiesAsync(InstagramSite.Origin);
            State = InstagramSite.NextState(State, web.Source, cookies.Any(cookie => cookie.Name == InstagramSite.SessionCookieName));
        }
        catch (COMException ex)
        {
            // The app is closing, or the page's process has just ended.
            Trace.TraceWarning($"The login could not be checked: {ex.HResult:X}");
        }
    }

    private void OnNavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    {
        var target = InstagramSite.Classify(args.Uri);
        if (target == LinkTarget.InApp)
        {
            _navigation = args.NavigationId;

            // While the app tries again by itself, the reason stays on screen.
            if (!IsOffline)
            {
                LoadError = "";
                IsLoading = true;
            }

            return;
        }

        args.Cancel = true;
        if (args.IsUserInitiated || args.IsRedirected)
        {
            OpenOutside(target, args.Uri);
        }
    }

    private async void OnNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        IsLoading = false;
        if (args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
        {
            // With an HTTP status, Instagram answered and its own page explains the problem.
            var isOffline = !args.IsSuccess && args.HttpStatusCode == 0;
            if (isOffline && !IsOffline)
            {
                Trace.TraceWarning($"Instagram could not be loaded: {args.WebErrorStatus}");
            }

            IsOffline = isOffline;
        }

        if (!IsOffline)
        {
            _ready.TrySetResult();
            await UpdateStateAsync();
            return;
        }

        if (_ready.Task.IsCompleted)
        {
            _ready = new();
        }

        LoadError = "Instagram can't be reached. Check your internet connection.";
        await UpdateStateAsync();
        await Task.Delay(BetweenTries);

        // Another page may be on its way by now.
        if (args.NavigationId == _navigation)
        {
            try
            {
                _web?.Reload();
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
                // The app is closing, or the page's process has just ended.
                Trace.TraceWarning($"Instagram's page could not be loaded again: {ex.HResult:X}");
            }
        }
    }

    private async void OnNewWindowRequested(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs args)
    {
        // Instagram opens windows for calls, sometimes with the address to follow. Everything else goes to the default browser.
        args.Handled = true;
        var target = InstagramSite.Classify(args.Uri);
        if (target == LinkTarget.InApp || args.Uri == "about:blank")
        {
            using var deferral = args.GetDeferral();
            await OpenCallAsync(args.Uri, args);
            deferral.Complete();
        }
        else if (args.IsUserInitiated)
        {
            OpenOutside(target, args.Uri);
        }
    }

    private void OnProcessFailed(CoreWebView2 sender, CoreWebView2ProcessFailedEventArgs args)
    {
        Trace.TraceError($"Web view process failed: {args.ProcessFailedKind}, {args.Reason}");
        switch (args.ProcessFailedKind)
        {
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                IsLoading = false;
                _web = null;
                State = SessionState.Unavailable;
                break;
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
                IsLoading = false;
                LoadError = "This page stopped working. Try again to reload it.";
                break;
        }
    }

    private static async void OpenOutside(LinkTarget target, string address)
    {
        if (target == LinkTarget.DefaultBrowser)
        {
            await Launcher.LaunchUriAsync(new Uri(address));
        }
    }
}
