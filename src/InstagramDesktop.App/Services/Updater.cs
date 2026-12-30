using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramDesktop.Infrastructure.Updates;

namespace InstagramDesktop.App.Services;

/// <summary>Says when there is a newer version of the app, and installs it when the user wants that.</summary>
public sealed partial class Updater(Releases releases, PostActions actions) : ObservableObject
{
    public static Version Current { get; } = typeof(App).Assembly.GetName().Version!;

    /// <summary>The newer version, or null.</summary>
    [ObservableProperty]
    public partial AppUpdate? Available { get; private set; }

    /// <summary>What it is doing or has found.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsInstalling { get; private set; }

    /// <summary>Looks for a new version from time to time, for as long as the app runs.</summary>
    public async Task WatchAsync()
    {
        // The start of the app comes first.
        await Task.Delay(TimeSpan.FromSeconds(30));
        releases.DeleteFiles();
        while (true)
        {
            await CheckAsync();
            await Task.Delay(TimeSpan.FromHours(6));
        }
    }

    /// <returns>Whether GitHub could be asked.</returns>
    public async Task<bool> CheckAsync()
    {
        if (IsInstalling)
        {
            return true;
        }

        Status = "Looking for a new version…";
        try
        {
            Available = await releases.FindAsync(Current);
            Status = Available is { } update ? $"Version {update.Version} is here." : "This is the newest version.";
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            Trace.TraceWarning($"Looking for a new version failed: {(ex as HttpRequestException)?.StatusCode.ToString() ?? ex.GetType().Name}");
            Status = "GitHub could not be reached. Try again later.";
            return false;
        }
    }

    /// <summary>Downloads the new version and starts its setup, which closes this app and opens the new one.</summary>
    public async Task InstallAsync()
    {
        if (IsInstalling || Available is not { } update)
        {
            return;
        }

        IsInstalling = true;
        Status = "Downloading…";
        try
        {
            var progress = new Progress<double>(part => Status = $"Downloading… {part:P0}");
            var file = await Task.Run(() => releases.DownloadAsync(update, progress));
            Status = "Installing…";

            // Not started from the folder of the app, because Windows could not replace that then.
            using var setup = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(file) });

            // The app only gets past this if the setup did not close it. The setup itself says why.
            await setup!.WaitForExitAsync();
            Status = $"Version {update.Version} is not installed yet.";
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception)
        {
            Trace.TraceWarning($"The update failed: {(ex as HttpRequestException)?.StatusCode.ToString() ?? ex.GetType().Name}");
            Status = "The update did not work. Try again later.";
            actions.Report(Status);
        }
        finally
        {
            IsInstalling = false;
        }
    }
}
