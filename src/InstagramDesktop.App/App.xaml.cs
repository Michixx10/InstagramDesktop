using System.Diagnostics;
using System.Runtime.InteropServices;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.ViewModels;
using InstagramDesktop.Core.Interfaces;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure;
using InstagramDesktop.Infrastructure.Integration;
using InstagramDesktop.Infrastructure.Media;
using InstagramDesktop.Infrastructure.Settings;
using InstagramDesktop.Infrastructure.Updates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using LaunchActivatedEventArgs = Microsoft.UI.Xaml.LaunchActivatedEventArgs;

namespace InstagramDesktop.App;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        StartLog();
        UnhandledException += (_, e) => Trace.TraceError($"Unhandled exception: {e.Exception}");
    }

    public static IServiceProvider Services { get; } = new ServiceCollection()
        .AddSingleton(new SettingsStore(AppPaths.Settings))
        .AddSingleton(new PrivateStore<LastVisit>(AppPaths.LastVisit))
        .AddSingleton(new PrivateStore<Recipient[]>(AppPaths.Pinned))
        .AddSingleton(new PrivateStore<Dictionary<string, string>>(AppPaths.Unsent))
        .AddSingleton(new DraftStore(AppPaths.Drafts, AppPaths.DraftFiles))
        .AddSingleton(IntegrationServiceOptions.FindFrom(AppContext.BaseDirectory))
        .AddSingleton<IIntegrationService, IntegrationService>()
        .AddSingleton<WebSession>()
        .AddSingleton<FeatureLog>()
        .AddSingleton<InstagramApi>()
        .AddSingleton<InstagramLists>()
        .AddSingleton<Stories>()
        .AddSingleton<Chats>()
        .AddSingleton<LiveChats>()
        .AddSingleton<Pins>()
        .AddSingleton<HomeFeed>()
        .AddSingleton<Profiles>()
        .AddSingleton<PostActions>()
        .AddSingleton<SearchFeed>()
        .AddSingleton<InboxFeed>()
        .AddSingleton<Visits>()
        .AddSingleton<Notifier>()
        .AddSingleton<Background>()
        .AddSingleton<MediaSaver>()
        // Only Instagram's own media servers were checked, so it follows them nowhere else. They need no login, and get none.
        .AddSingleton(new VideoLoader(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }))
        .AddSingleton(new Releases(new SocketsHttpHandler { UseCookies = false }, AppPaths.Update))
        .AddSingleton<Updater>()
        .AddSingleton<Publisher>()
        .AddSingleton<OwnContent>()
        .AddSingleton<ActivityFeed>()
        .AddSingleton<Checkup>()
        .AddSingleton(new ThemeFiles(AppPaths.Themes))
        .AddSingleton<ThemeService>()
        .AddSingleton<IntegrationStatusViewModel>()
        .AddSingleton<SettingsViewModel>()
        .AddSingleton<MainWindow>()
        .BuildServiceProvider();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Two copies would fight over the same Instagram session, so a second one hands over to the first.
        var first = AppInstance.FindOrRegisterForKey("main");
        if (!first.IsCurrent)
        {
            // Only the copy the user just started may bring a window to the front, so it passes that on.
            AllowSetForegroundWindow(first.ProcessId);
            await first.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
            Environment.Exit(0);
        }

        var window = Services.GetRequiredService<MainWindow>();
        first.Activated += (_, _) => window.DispatcherQueue.TryEnqueue(window.Restore);
        if (Environment.GetCommandLineArgs().Contains(Background.Argument))
        {
            window.StartUnseen();
        }
        else
        {
            window.Activate();
        }

        Services.GetRequiredService<Background>().Attach(window);
        Services.GetRequiredService<Notifier>().Attach(window);
        _ = Services.GetRequiredService<LiveChats>().ListenAsync();

        // They delete what they keep when the user logs out, also if nothing has used them before.
        _ = Services.GetRequiredService<Publisher>();
        _ = Services.GetRequiredService<Pins>();
        ListenForQuit(window);

        // A call window alone would keep the app running without the window that a second start brings back.
        // Not with Exit: while that takes the window apart, motion that has just ended still calls back, and what it touches is gone. That crashed the app.
        window.Closed += (_, _) => Environment.Exit(0);

        // Nothing stops the service on exit: it shuts itself down when this process ends, even after a crash.
        _ = Task.Run(Services.GetRequiredService<IIntegrationService>().StartAsync);
        _ = Task.Run(FilePicker.DeleteFiles);
#if !DEBUG
        _ = Services.GetRequiredService<Updater>().WatchAsync();
#endif
    }

    /// <summary>The setup closes the app like this, because closing the window may only hide it.</summary>
    private static void ListenForQuit(MainWindow window)
    {
        var quit = new EventWaitHandle(false, EventResetMode.AutoReset, $"InstagramDesktop.Quit.{Environment.ProcessId}");
        ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => window.DispatcherQueue.TryEnqueue(window.Quit), null, Timeout.Infinite, executeOnlyOnce: true);
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint process);

    private static void StartLog()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Logs);
            var log = Path.Combine(AppPaths.Logs, "app.log");
            if (File.Exists(log))
            {
                File.Move(log, Path.Combine(AppPaths.Logs, "app.previous.log"), overwrite: true);
            }

            Trace.Listeners.Add(new TextWriterTraceListener(log) { TraceOutputOptions = TraceOptions.DateTime });
            Trace.AutoFlush = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another window owns the log. The app works without one.
        }
    }
}
