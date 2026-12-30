using Windows.Media.Core;
using Windows.Media.Playback;

namespace InstagramDesktop.App.Services;

internal static class Players
{
    /// <summary>
    /// Ends a player and what it plays, on another thread. Windows waits for its media controls here and draws the window meanwhile.
    /// If the window is being drawn already, such as when a list puts another post in a row, that ends the whole app.
    /// </summary>
    public static void End(MediaPlayer player) => Task.Run(() =>
    {
        var source = player.Source;
        player.Dispose();
        (source as MediaSource ?? (source as MediaPlaybackItem)?.Source)?.Dispose();
    });
}
