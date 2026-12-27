using System.Diagnostics;
using System.Text.Json;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.App.Services;

/// <summary>Hears about messages and typing in the moment it happens, through the website's own connection. Use this class on the UI thread only.</summary>
public sealed class LiveChats(Chats chats, WebSession session)
{
    // The home page comes first when the app starts.
    private static readonly TimeSpan ShortestPause = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(5);

    /// <summary>Whether news come by themselves right now. Otherwise, whoever needs them has to ask.</summary>
    public bool IsOn { get; private set; }

    public event Action<LiveNews>? Heard;

    /// <summary>Goes on for as long as the app runs.</summary>
    public async Task ListenAsync()
    {
        var pause = ShortestPause;
        while (true)
        {
            await session.WaitForPageAsync();
            if (!IsOn)
            {
                await Task.Delay(pause);
            }

            if (session.State != SessionState.SignedIn)
            {
                IsOn = false;
                continue;
            }

            try
            {
                var news = await chats.ListenAsync();
                IsOn = news.IsConnected;
                pause = ShortestPause;
                Heard?.Invoke(news);
            }
            catch (Exception ex) when (ex is InstagramException or JsonException)
            {
                // The page was loaded again, or the website works differently now.
                Trace.TraceWarning($"Live messages have stopped: {ex.GetType().Name}");
                pause = IsOn ? ShortestPause : TimeSpan.FromTicks(Math.Min(pause.Ticks * 2, LongestPause.Ticks));
                IsOn = false;
            }
        }
    }
}
