using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.Graphics;

namespace InstagramDesktop.App;

/// <summary>A call. Instagram's own page does the talking, because it is the only one that can.</summary>
public sealed partial class CallWindow : Window
{
    private readonly WebView2 _view = new() { DefaultBackgroundColor = Microsoft.UI.Colors.Black };

    public CallWindow()
    {
        Title = "Instagram call";
        AutomationProperties.SetName(_view, "Call");
        Content = _view;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        AppWindow.Resize(new SizeInt32(1280, 800));

        // Closing the window hangs up.
        Closed += (_, _) => _view.Close();
    }

    /// <returns>The page, or null if it could not start.</returns>
    public async Task<CoreWebView2?> AttachAsync(CoreWebView2Environment environment)
    {
        try
        {
            await _view.EnsureCoreWebView2Async(environment);
        }
        catch (Exception ex)
        {
            Trace.TraceError($"The call window could not start: {ex}");
            Close();
            return null;
        }

        var web = _view.CoreWebView2;
        web.Settings.AreHostObjectsAllowed = false;
        web.Settings.IsWebMessageEnabled = false;
        web.Settings.IsStatusBarEnabled = false;
        web.WindowCloseRequested += (_, _) => Close();
        return web;
    }
}
