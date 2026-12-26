using System.Diagnostics;
using InstagramDesktop.Core.Configuration;
using InstagramDesktop.Infrastructure.Settings;
using Microsoft.Win32;

namespace InstagramDesktop.App.Services;

/// <summary>Keeps the app running without its window, and starts it like that with Windows, as far as the user wants it.</summary>
public sealed class Background(SettingsStore settings)
{
    /// <summary>Tells the app to start without its window.</summary>
    public const string Argument = "--background";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "InstagramDesktop";

    private MainWindow? _window;
    private Tray? _tray;

    /// <summary>Whether closing the window only hides it.</summary>
    public bool KeepsRunning => _tray is not null;

    public void Attach(MainWindow window)
    {
        _window = window;
        window.Closed += (_, _) => _tray?.Dispose();
        Update();
    }

    public void Change(AppSettings wanted)
    {
        settings.Current = wanted;
        Update();
    }

    private void Update()
    {
        var wanted = settings.Current;
        if (wanted.KeepsRunning && _tray is null && _window is { } window)
        {
            _tray = new Tray(WinRT.Interop.WindowNative.GetWindowHandle(window), MainWindow.IconFile, window.Restore, window.Quit);
        }
        else if (!wanted.KeepsRunning)
        {
            _tray?.Dispose();
            _tray = null;
        }

#if !DEBUG
        StartWithWindows(wanted is { KeepsRunning: true, StartsWithWindows: true });
#endif
    }

    private static void StartWithWindows(bool isWanted)
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (isWanted)
            {
                run.SetValue(RunName, $"\"{Environment.ProcessPath}\" {Argument}");
            }
            else
            {
                run.DeleteValue(RunName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Trace.TraceWarning($"Starting with Windows could not be changed: {ex.GetType().Name}");
        }
    }
}
