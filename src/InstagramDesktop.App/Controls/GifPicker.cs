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

/// <summary>Searches moving pictures on GIPHY, which is where Instagram has them from. One press sends one.</summary>
public sealed partial class GifPicker : UserControl
{
    private const int ColumnCount = 3;
    private const double Gap = 6;

    // Players take a lot of memory, so only those near the view exist.
    private const double Near = 80;
    private const double Far = 300;

    private readonly Chats _chats = App.Services.GetRequiredService<Chats>();
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly Dictionary<Button, MediaPlayer> _players = [];
    private readonly StackPanel[] _columns = [.. Enumerable.Range(0, ColumnCount).Select(_ => new StackPanel { Spacing = Gap })];
    private readonly TextBox _search = new() { PlaceholderText = "Search GIPHY", CornerRadius = new CornerRadius(8) };
    private readonly ScrollViewer _scroller = new() { Padding = new Thickness(0, 0, 12, 0) };
    private readonly TextBlock _status = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Text = "Loading…" };

    public GifPicker()
    {
        AutomationProperties.SetName(_search, "Search GIPHY");
        var wall = new Grid { ColumnSpacing = Gap };
        for (var i = 0; i < ColumnCount; i++)
        {
            wall.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(_columns[i], i);
            wall.Children.Add(_columns[i]);
        }

        _scroller.Content = wall;
        var root = new Grid { RowSpacing = 8, RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition() }, Children = { _search, _scroller, _status } };
        Grid.SetRow(_scroller, 1);
        Grid.SetRow(_status, 1);
        Content = root;
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            _ = FindAsync();
        };
        _search.TextChanged += (_, _) =>
        {
            _typing.Stop();
            _typing.Start();
        };
        Loaded += (_, _) => _ = FindAsync();
        Unloaded += (_, _) =>
        {
            _typing.Stop();
            Clear();
        };
    }

    public event Action<Gif>? Picked;

    private async Task FindAsync()
    {
        var words = _search.Text.Trim();
        IReadOnlyList<Gif> found = [];
        var problem = "No GIFs found.";
        try
        {
            found = await _chats.FindGifsAsync(words);
        }
        catch (Exception ex) when (ex is InstagramException or JsonException)
        {
            problem = ex is InstagramException ? ex.Message : "Instagram sent something the app could not read.";
        }

        if (words != _search.Text.Trim() || !IsLoaded)
        {
            return;
        }

        Clear();
        _scroller.ChangeView(null, 0, null, disableAnimation: true);
        _status.Text = found.Count == 0 ? problem : "";
        var heights = new double[ColumnCount];
        foreach (var gif in found)
        {
            // Each one goes where there is most room, in its own shape.
            var ratio = Math.Clamp(gif.Ratio, 0.4, 2);
            var column = Array.IndexOf(heights, heights.Min());
            heights[column] += ratio + 0.05;
            _columns[column].Children.Add(Create(gif, ratio));
        }
    }

    private Button Create(Gif gif, double ratio)
    {
        var frame = new Border { CornerRadius = new CornerRadius(8), Style = (Style)Application.Current.Resources["PlaceholderStyle"] };
        frame.SizeChanged += (_, e) => frame.Height = e.NewSize.Width * ratio;
        var button = new Button { Content = frame, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Style = (Style)Application.Current.Resources["PlainButtonStyle"] };
        AutomationProperties.SetName(button, gif.Description.Length > 0 ? gif.Description : "GIF");
        button.Click += (_, _) => Picked?.Invoke(gif);
        button.EffectiveViewportChanged += (_, e) =>
        {
            if (e.BringIntoViewDistanceY < Near && !_players.ContainsKey(button))
            {
                Play(button, frame, gif);
            }
            else if (e.BringIntoViewDistanceY > Far && _players.Remove(button, out var player))
            {
                frame.Child = null;
                Players.End(player);
            }
        };
        return button;
    }

    private void Play(Button button, Border frame, Gif gif)
    {
        var player = new MediaPlayer { AutoPlay = Motion.CanMove, IsLoopingEnabled = true, IsMuted = true, Source = MediaSource.CreateFromUri(gif.Video) };
        player.CommandManager.IsEnabled = false;
        _players[button] = player;
        var screen = new MediaPlayerElement { IsHitTestVisible = false, IsTabStop = false, Opacity = 0, Stretch = Stretch.UniformToFill };
        screen.SetMediaPlayer(player);
        frame.Child = screen;

        // Before its first picture a video is black.
        player.PlaybackSession.PlaybackStateChanged += (session, _) =>
        {
            if (session.PlaybackState is MediaPlaybackState.Playing or MediaPlaybackState.Paused)
            {
                DispatcherQueue.TryEnqueue(() => screen.Opacity = 1);
            }
        };
    }

    private void Clear()
    {
        foreach (var column in _columns)
        {
            column.Children.Clear();
        }

        foreach (var player in _players.Values)
        {
            Players.End(player);
        }

        _players.Clear();
    }
}
