using System.Text.Json;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace InstagramDesktop.App.Controls;

/// <summary>Searches moving pictures to send.</summary>
public static class GifPicker
{
    private const int Most = 24;

    public static void Open(FrameworkElement anchor, Action<Gif> picked)
    {
        var chats = App.Services.GetRequiredService<Chats>();
        var typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        var players = new List<MediaPlayer>();
        var box = new TextBox { PlaceholderText = "Search GIFs", CornerRadius = new CornerRadius(8) };
        AutomationProperties.SetName(box, "Search GIFs");
        var grid = new GridView { Height = 320, IsItemClickEnabled = true, SelectionMode = ListViewSelectionMode.None };
        AutomationProperties.SetName(grid, "GIFs");
        var status = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Text = "Loading…" };
        var flyout = new Flyout
        {
            Content = new StackPanel { Width = 340, Spacing = 8, Children = { box, new Grid { Children = { grid, status } } } },
            ShouldConstrainToRootBounds = false,
        };

        void StopAll()
        {
            grid.Items.Clear();
            players.ForEach(player => player.Dispose());
            players.Clear();
        }

        async Task FindAsync()
        {
            var words = box.Text.Trim();
            IReadOnlyList<Gif> found = [];
            try
            {
                found = await chats.FindGifsAsync(words);
            }
            catch (Exception ex) when (ex is InstagramException or JsonException)
            {
                // The empty list says it.
            }

            if (words != box.Text.Trim() || !flyout.IsOpen)
            {
                return;
            }

            StopAll();
            status.Text = found.Count == 0 ? "No GIFs found." : "";
            foreach (var gif in found.Take(Most))
            {
                var player = new MediaPlayer { AutoPlay = Motion.CanMove, IsLoopingEnabled = true, IsMuted = true, Source = MediaSource.CreateFromUri(gif.Video) };
                player.CommandManager.IsEnabled = false;
                players.Add(player);
                var screen = new MediaPlayerElement { Width = 100, Height = 100, IsHitTestVisible = false, IsTabStop = false, Stretch = Stretch.UniformToFill, Tag = gif };
                screen.SetMediaPlayer(player);
                AutomationProperties.SetName(screen, gif.Description);
                grid.Items.Add(screen);
            }
        }

        typing.Tick += (_, _) =>
        {
            typing.Stop();
            _ = FindAsync();
        };
        box.TextChanged += (_, _) =>
        {
            typing.Stop();
            typing.Start();
        };
        grid.ItemClick += (_, e) =>
        {
            flyout.Hide();
            picked((Gif)((FrameworkElement)e.ClickedItem).Tag);
        };
        flyout.Opened += (_, _) => _ = FindAsync();
        flyout.Closed += (_, _) =>
        {
            typing.Stop();
            StopAll();
        };
        flyout.ShowAt(anchor);
    }
}
