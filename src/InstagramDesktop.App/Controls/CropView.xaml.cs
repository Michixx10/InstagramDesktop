using InstagramDesktop.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Media.Core;
using Windows.Media.Playback;
using VirtualKey = Windows.System.VirtualKey;

namespace InstagramDesktop.App.Controls;

/// <summary>Shows a photo or video through the shape of the post. It can be moved and zoomed.</summary>
public sealed partial class CropView : UserControl
{
    private const double KeyStep = 0.02;

    private readonly DispatcherTimer _linesTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private MediaPlayer? _player;

    public CropView()
    {
        InitializeComponent();
        _linesTimer.Tick += (_, _) =>
        {
            _linesTimer.Stop();
            Motion.FadeTo(Lines, 0);
            Moved?.Invoke();
        };
        Unloaded += (_, _) => Item = null;
    }

    /// <summary>The user has moved or zoomed the picture and is done.</summary>
    public event Action? Moved;

    /// <summary>The user pressed the picture. Has the place, from 0 to 1.</summary>
    public event Action<double, double>? Pressed;

    public DraftItem? Item
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field?.PropertyChanged -= OnItemChanged;
            field = value;
            field?.PropertyChanged += OnItemChanged;
            Photo.Source = value?.Picture;
            ShowVideo();
            Arrange();
        }
    }

    /// <summary>The shape of the post, as width divided by height.</summary>
    public double Ratio
    {
        get;
        set
        {
            field = value;
            Arrange();
        }
    } = 1;

    public bool IsPlaying
    {
        get;
        set
        {
            field = value;
            if (value)
            {
                _player?.Play();
            }
            else
            {
                _player?.Pause();
            }
        }
    }

    public void ShowSound() => _player?.IsMuted = Item?.IsMuted ?? true;

    /// <summary>Shows the video at a moment, for choosing where it starts, ends or what its cover is.</summary>
    public void Seek(double seconds) => _player?.PlaybackSession.Position = TimeSpan.FromSeconds(seconds);

    /// <summary>Shows who is tagged where.</summary>
    public void ShowTags()
    {
        Labels.Children.Clear();
        foreach (var tag in Item is { IsVideo: false } item ? item.Tags : [])
        {
            var label = new Border
            {
                Padding = new Thickness(8, 4, 8, 4),
                Background = (Brush)Application.Current.Resources["IgOverlayBrush"],
                CornerRadius = new CornerRadius(8),
                IsHitTestVisible = false,
                Child = new TextBlock { Text = tag.Person.Username, FontSize = 12, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) },
            };
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(label, Math.Clamp((tag.X * Window.Width) - (label.DesiredSize.Width / 2), 0, Math.Max(0, Window.Width - label.DesiredSize.Width)));
            Canvas.SetTop(label, Math.Clamp(tag.Y * Window.Height, 0, Math.Max(0, Window.Height - label.DesiredSize.Height)));
            Labels.Children.Add(label);
        }
    }

    private void ShowVideo()
    {
        Film.SetMediaPlayer(null);
        if (_player is not null)
        {
            Players.End(_player);
            _player = null;
        }

        Film.Visibility = Views.Show.When(Item is { IsVideo: true });
        if (Item is not { IsVideo: true } item)
        {
            return;
        }

        var player = _player = new MediaPlayer
        {
            Source = MediaSource.CreateFromUri(new Uri(item.File)),
            IsMuted = item.IsMuted,
            AutoPlay = IsPlaying,
        };
        player.CommandManager.IsEnabled = false;
        player.PlaybackSession.PositionChanged += (session, _) =>
        {
            // Only the part that is shared plays, over and over.
            if (session.PlaybackState == MediaPlaybackState.Playing && session.Position.TotalSeconds > item.End)
            {
                session.Position = TimeSpan.FromSeconds(item.Start);
            }
        };
        player.MediaEnded += (sender, _) =>
        {
            sender.PlaybackSession.Position = TimeSpan.FromSeconds(item.Start);
            sender.Play();
        };
        Film.SetMediaPlayer(player);
    }

    private void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DraftItem.Picture))
        {
            Photo.Source = Item?.Picture;
        }
        else
        {
            Arrange();
        }
    }

    private void OnRoomSizeChanged(object sender, SizeChangedEventArgs e) => Arrange();

    private void Arrange()
    {
        if (Item is not { } item || Room.ActualWidth == 0 || Room.ActualHeight == 0)
        {
            return;
        }

        var width = Math.Min(Room.ActualWidth, Room.ActualHeight * Ratio);
        Window.Width = width;
        Window.Height = width / Ratio;
        Window.Clip = new RectangleGeometry { Rect = new Rect(0, 0, Window.Width, Window.Height) };
        var area = item.AreaFor(Ratio);
        var scale = width / area.Width;
        foreach (var view in new FrameworkElement[] { Photo, Film })
        {
            view.Width = item.Width * scale;
            view.Height = item.Height * scale;
            Canvas.SetLeft(view, -area.X * scale);
            Canvas.SetTop(view, -area.Y * scale);
        }

        ShowTags();
    }

    /// <summary>Moves the picture by a part of what is seen, and zooms it.</summary>
    private void Move(double across, double down, double zoom)
    {
        if (Item is not { } item)
        {
            return;
        }

        // From where it really is, so nothing has to be undone at an edge first.
        var area = item.AreaFor(Ratio);
        item.CenterX = (area.X + (area.Width * (0.5 + across))) / item.Width;
        item.CenterY = (area.Y + (area.Height * (0.5 + down))) / item.Height;
        item.Zoom = Math.Clamp(item.Zoom * zoom, 1, DraftItem.LargestZoom);
        Arrange();
        Motion.FadeTo(Lines, 1);
        _linesTimer.Stop();
        _linesTimer.Start();
    }

    private void OnManipulationDelta(object sender, ManipulationDeltaRoutedEventArgs e) =>
        Move(-e.Delta.Translation.X / Window.Width, -e.Delta.Translation.Y / Window.Height, e.Delta.Scale);

    private void OnWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        Move(0, 0, Math.Pow(1.1, e.GetCurrentPoint(Window).Properties.MouseWheelDelta / 120.0));
        e.Handled = true;
    }

    private void OnTapped(object sender, TappedRoutedEventArgs e)
    {
        var at = e.GetPosition(Window);
        Pressed?.Invoke(at.X / Window.Width, at.Y / Window.Height);
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var (across, down, zoom) = e.Key switch
        {
            VirtualKey.Left => (-KeyStep, 0, 1),
            VirtualKey.Right => (KeyStep, 0, 1),
            VirtualKey.Up => (0, -KeyStep, 1),
            VirtualKey.Down => (0, KeyStep, 1),
            VirtualKey.Add or (VirtualKey)187 => (0, 0, 1.1),
            VirtualKey.Subtract or (VirtualKey)189 => (0, 0, 1 / 1.1),
            _ => (0.0, 0.0, 0.0),
        };
        if (zoom > 0)
        {
            Move(across, down, zoom);
            e.Handled = true;
        }
    }
}
