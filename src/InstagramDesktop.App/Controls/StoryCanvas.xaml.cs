using System.Runtime.InteropServices.WindowsRuntime;
using InstagramDesktop.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.UI;

namespace InstagramDesktop.App.Controls;

/// <summary>A story the user is making: a photo that can be moved, with words and drawings on it. A video is shared as it is.</summary>
public sealed partial class StoryCanvas : UserControl
{
    private readonly Dictionary<StoryText, Border> _labels = [];
    private Polyline? _line;
    private MediaPlayer? _player;

    public StoryCanvas()
    {
        InitializeComponent();
        Unloaded += (_, _) => Item = null;
    }

    /// <summary>The user pressed these words.</summary>
    public event Action<StoryText>? TextPicked;

    /// <summary>The pen, or null while the picture itself is moved.</summary>
    public Color? Pen { get; set; }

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

    public DraftItem? Item
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            Film.SetMediaPlayer(null);
            if (_player is not null)
            {
                Players.End(_player);
                _player = null;
            }

            ShowAll();
            if (value is { IsVideo: true })
            {
                _player = new MediaPlayer { Source = MediaSource.CreateFromUri(new Uri(value.File)), IsLoopingEnabled = true, IsMuted = value.IsMuted, AutoPlay = IsPlaying };
                _player.CommandManager.IsEnabled = false;
                Film.SetMediaPlayer(_player);
            }
        }
    }

    public void ShowSound() => _player?.IsMuted = Item?.IsMuted ?? true;

    public void ShowAll()
    {
        Lines.Children.Clear();
        Words.Children.Clear();
        _labels.Clear();
        Film.Visibility = Views.Show.When(Item is { IsVideo: true });
        Photo.Source = Item is { IsVideo: false } ? Item.Picture : null;
        if (Item is not { } item)
        {
            return;
        }

        Sheet.Background = new SolidColorBrush(item.Background);
        ShowPlace();
        foreach (var stroke in item.Strokes)
        {
            Lines.Children.Add(CreateLine(stroke));
        }

        foreach (var text in item.Texts)
        {
            ShowText(text);
        }
    }

    /// <summary>Shows words that are new or have changed.</summary>
    public void ShowText(StoryText text)
    {
        if (!_labels.TryGetValue(text, out var label))
        {
            // Everyone sees this, so it does not take the font of the theme.
            _labels[text] = label = new Border { Padding = new Thickness(30, 12, 30, 18), CornerRadius = new CornerRadius(24), ManipulationMode = ManipulationModes.TranslateX | ManipulationModes.TranslateY | ManipulationModes.Scale, MaxWidth = 1020, Child = new TextBlock { FontFamily = FontFamily.XamlAutoFontFamily, TextWrapping = TextWrapping.Wrap, HorizontalTextAlignment = TextAlignment.Center, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold } };
            label.PointerPressed += (_, e) =>
            {
                TextPicked?.Invoke(text);
                e.Handled = true;
            };
            label.ManipulationDelta += (_, e) =>
            {
                text.X = Math.Clamp(text.X + e.Delta.Translation.X, 0, Sheet.Width);
                text.Y = Math.Clamp(text.Y + e.Delta.Translation.Y, 0, Sheet.Height);
                text.Size = Math.Clamp(text.Size * e.Delta.Scale, StoryText.Smallest, StoryText.Largest);
                Put(text, label);
                e.Handled = true;
            };
            label.SizeChanged += (_, _) => Put(text, label);
            Words.Children.Add(label);
        }

        var block = (TextBlock)label.Child;
        block.Text = text.Text;
        block.FontSize = text.Size;

        // On a patch, the words take the colour that can be read on it.
        var isLight = (text.Color.R * 0.3) + (text.Color.G * 0.59) + (text.Color.B * 0.11) > 150;
        block.Foreground = new SolidColorBrush(!text.HasPatch ? text.Color : isLight ? Microsoft.UI.Colors.Black : Microsoft.UI.Colors.White);
        label.Background = new SolidColorBrush(text.HasPatch ? text.Color : Microsoft.UI.Colors.Transparent);
        AutomationProperties.SetName(label, text.Text);
        Put(text, label);
    }

    public void RemoveText(StoryText text)
    {
        Item?.Texts.Remove(text);
        if (_labels.Remove(text, out var label))
        {
            Words.Children.Remove(label);
        }
    }

    public void Undo()
    {
        if (Item is { Strokes.Count: > 0 } item)
        {
            item.Strokes.RemoveAt(item.Strokes.Count - 1);
            Lines.Children.RemoveAt(Lines.Children.Count - 1);
        }
    }

    /// <summary>Writes the story as a picture in its full size. The canvas has to be on screen.</summary>
    internal async Task<(string File, int Width, int Height)> SaveAsync()
    {
        // The size is given in the display's units, so rounding can make it a pixel larger or smaller.
        var scale = XamlRoot.RasterizationScale;
        Photo.Source = await Pictures.LargeAsync(Item!);
        UpdateLayout();
        var drawn = new RenderTargetBitmap();
        await drawn.RenderAsync(Sheet, (int)Math.Round(Sheet.Width / scale), (int)Math.Round(Sheet.Height / scale));
        var pixels = (await drawn.GetPixelsAsync()).ToArray();
        return (await Pictures.SaveAsync(new PixelPicture(pixels, drawn.PixelWidth, drawn.PixelHeight)), drawn.PixelWidth, drawn.PixelHeight);
    }

    private void Put(StoryText text, Border label)
    {
        Canvas.SetLeft(label, text.X - (label.ActualWidth / 2));
        Canvas.SetTop(label, text.Y - (label.ActualHeight / 2));
    }

    private void ShowPlace()
    {
        Place.ScaleX = Place.ScaleY = Item!.StoryScale;
        Place.TranslateX = Item.StoryX;
        Place.TranslateY = Item.StoryY;
    }

    private static Polyline CreateLine(StoryStroke stroke)
    {
        var line = new Polyline
        {
            Stroke = new SolidColorBrush(stroke.Color),
            StrokeThickness = stroke.Width,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        foreach (var point in stroke.Points)
        {
            line.Points.Add(point);
        }

        return line;
    }

    private void OnSheetDelta(object sender, ManipulationDeltaRoutedEventArgs e)
    {
        if (Item is { IsVideo: false } item && Pen is null)
        {
            item.StoryX = Math.Clamp(item.StoryX + e.Delta.Translation.X, -Sheet.Width, Sheet.Width);
            item.StoryY = Math.Clamp(item.StoryY + e.Delta.Translation.Y, -Sheet.Height, Sheet.Height);
            item.StoryScale = Math.Clamp(item.StoryScale * e.Delta.Scale, 0.3, 6);
            ShowPlace();
        }
    }

    private void OnWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (Item is { IsVideo: false } item)
        {
            item.StoryScale = Math.Clamp(item.StoryScale * Math.Pow(1.1, e.GetCurrentPoint(Sheet).Properties.MouseWheelDelta / 120.0), 0.3, 6);
            ShowPlace();
            e.Handled = true;
        }
    }

    private void OnSheetPressed(object sender, PointerRoutedEventArgs e)
    {
        if (Item is { IsVideo: false } item && Pen is { } color && Sheet.CapturePointer(e.Pointer))
        {
            // A dot, if it is not moved.
            var at = e.GetCurrentPoint(Sheet).Position;
            var stroke = new StoryStroke(color, 18, [at, new(at.X + 0.1, at.Y)]);
            item.Strokes.Add(stroke);
            Lines.Children.Add(_line = CreateLine(stroke));
        }
    }

    private void OnSheetMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_line is not null && Item is { Strokes: [.., var stroke] })
        {
            var at = e.GetCurrentPoint(Sheet).Position;
            stroke.Points.Add(at);
            _line.Points.Add(at);
        }
    }

    private void OnSheetReleased(object sender, PointerRoutedEventArgs e) => _line = null;
}
