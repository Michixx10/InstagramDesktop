using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Interfaces;
using InstagramDesktop.Core.Models;
using Microsoft.UI.Dispatching;

namespace InstagramDesktop.App.ViewModels;

public sealed record CapabilityItem(string Key, string Name, string Status);

/// <summary>Live state of the account and the integration service, and what each feature can do.</summary>
public sealed partial class IntegrationStatusViewModel : ObservableObject
{
    private static readonly Dictionary<string, string> Names = new()
    {
        ["home_feed"] = "Home feed",
        ["interactions"] = "Likes and comments",
        ["profiles"] = "Profiles",
        ["stories"] = "Stories and highlights",
        ["reels"] = "Reels",
        ["messages"] = "Direct messages",
        ["explore"] = "Explore",
        ["search"] = "Search",
        ["uploads"] = "Photo and video uploads",
        ["notifications"] = "Notifications",
        ["notes"] = "Notes",
        ["live"] = "Watching live videos",
        ["calls"] = "Voice and video calls",
    };

    private readonly IIntegrationService _service;
    private readonly WebSession _session;
    private readonly PostActions _actions;
    private readonly FeatureLog _features;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();

    public IntegrationStatusViewModel(IIntegrationService service, WebSession session, PostActions actions, FeatureLog features)
    {
        _service = service;
        _session = session;
        _actions = actions;
        _features = features;
        _service.StateChanged += () => _dispatcher.TryEnqueue(async () => await RefreshAsync());
        _session.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName == nameof(WebSession.State))
            {
                await RefreshAsync();
            }
        };
        _actions.PropertyChanged += async (_, _) => await RefreshAsync();
        _features.PropertyChanged += async (_, _) => await RefreshAsync();
        _ = RefreshAsync();
    }

    [ObservableProperty]
    public partial string AccountText { get; private set; } = "";

    [ObservableProperty]
    public partial bool NeedsSignIn { get; private set; }

    [ObservableProperty]
    public partial bool CanSignOut { get; private set; }

    [ObservableProperty]
    public partial bool IsStarting { get; private set; }

    [ObservableProperty]
    public partial string StateText { get; private set; } = "";

    /// <summary>Shown on feature pages while capabilities are unknown, otherwise empty.</summary>
    [ObservableProperty]
    public partial string Notice { get; private set; } = "";

    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestartCommand))]
    public partial bool CanRestart { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<CapabilityItem> Capabilities { get; private set; } = [];

    public Task SignOutAsync() => _session.SignOutAsync();

    [RelayCommand]
    private void SignIn() => _session.SignIn();

    [RelayCommand(CanExecute = nameof(CanRestart))]
    private Task RestartAsync() => Task.Run(_service.StartAsync);

    private async Task RefreshAsync()
    {
        List<FeatureCapability> capabilities = [];
        var problem = "";
        foreach (IInstagramAdapter adapter in new IInstagramAdapter[] { _service, _session, _actions, _features })
        {
            try
            {
                capabilities.AddRange(await adapter.GetCapabilitiesAsync());
            }
            catch (IntegrationServiceException ex)
            {
                // The service's own health monitor handles recovery and raises StateChanged again.
                problem = ex.Message;
            }
        }

        // Everything changes together after the wait, so pages never show a half-updated state.
        var service = _service.State;
        var session = _session.State;
        Capabilities = [.. Core.Integration.Capabilities.Combine(capabilities).Select(ToItem)];
        CanRestart = service == ServiceState.Faulted;
        Error = _service.LastError ?? "";
        StateText = service switch
        {
            ServiceState.Running => "Running",
            ServiceState.Faulted => "Not running",
            _ => "Starting",
        };
        AccountText = session switch
        {
            SessionState.Starting => "Checking",
            SessionState.SignedOut => "Not logged in",
            SessionState.SigningIn => "Logging in. Open Home to continue.",
            SessionState.SecurityCheck => "Instagram needs you to confirm something. Open Home to continue.",
            SessionState.SignedIn => "Logged in",
            _ => "Unavailable",
        };
        NeedsSignIn = session == SessionState.SignedOut;
        CanSignOut = session is SessionState.SignedIn or SessionState.SecurityCheck;

        // Logging in does not need the service, so its problems only matter afterwards.
        var isServiceStarting = service is ServiceState.Stopped or ServiceState.Starting;
        IsStarting = session == SessionState.Starting || (isServiceStarting && !NeedsSignIn && session != SessionState.Unavailable);
        Notice = session switch
        {
            SessionState.Unavailable => "Instagram's web view could not start. Restart the app. If that doesn't help, reinstall Microsoft Edge WebView2.",
            _ when NeedsSignIn => "",
            _ when IsStarting => "Connecting…",
            _ when service == ServiceState.Faulted => "The integration service isn't running. Open Settings to see why.",
            _ => problem,
        };
    }

    private static CapabilityItem ToItem(FeatureCapability capability) => new(
        capability.Feature,
        Names.GetValueOrDefault(capability.Feature, capability.Feature),
        capability.Status switch
        {
            CapabilityStatus.Native => "Works natively",
            CapabilityStatus.Partial => "Partly supported",
            CapabilityStatus.WebView when capability.Feature is "live" or "calls" => "On Instagram's own page",

            // The app has its own page for these, but Instagram has not answered it yet.
            CapabilityStatus.WebView => "Not used yet",
            _ => "Needs login",
        });
}
