using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using InstagramDesktop.App.Services;
using InstagramDesktop.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace InstagramDesktop.App.Controls;

/// <summary>A sticker that moves. Windows' own picture control only shows the first picture of an animated WebP file.</summary>
public sealed partial class StickerView : UserControl
{
    public static readonly DependencyProperty AddressProperty = DependencyProperty.Register(
        nameof(Address), typeof(Uri), typeof(StickerView), new PropertyMetadata(null, (view, _) => ((StickerView)view).Restart()));

    // Scrolling back shows a sticker at once, as long as Windows does not need the memory.
    private static readonly Dictionary<(Uri Address, int Width), WeakReference<MovingPicture>> Known = [];

    // One clock for all, so many stickers cost no more than their pictures.
    private static readonly HashSet<StickerView> Moving = [];
    private static readonly DispatcherTimer Clock = CreateClock();

    private readonly Image _image = new();
    private readonly Border _waiting = new() { CornerRadius = new CornerRadius(12), Style = (Style)Application.Current.Resources["PlaceholderStyle"] };
    private MovingPicture? _picture;
    private WriteableBitmap? _bitmap;
    private int _shown;
    private CancellationTokenSource? _reading;

    public StickerView()
    {
        Content = new Grid { Children = { _waiting, _image } };
        IsTabStop = false;
        IsHitTestVisible = false;
        Show.WhileLoaded(this, Restart, Stop);
    }

    public Uri? Address
    {
        get => (Uri?)GetValue(AddressProperty);
        set => SetValue(AddressProperty, value);
    }

    private static DispatcherTimer CreateClock()
    {
        // Windows rounds this up to its own steps of about 16. Many stickers have a new frame every 30.
        var clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
        clock.Tick += (_, _) =>
        {
            foreach (var view in Moving.Where(view => view.XamlRoot is { IsHostVisible: true }))
            {
                view.Draw();
            }
        };
        return clock;
    }

    private static async Task<MovingPicture> ReadAsync(Uri address, int width, CancellationToken stop)
    {
        if (Known.TryGetValue((address, width), out var known) && known.TryGetTarget(out var picture))
        {
            return picture;
        }

        picture = await Task.Run(async () => await Pictures.ReadMovingAsync(await MediaSaver.ReadAsync(address, stop), width, stop), stop);
        Known[(address, width)] = new WeakReference<MovingPicture>(picture);
        return picture;
    }

    private void Stop()
    {
        // Files are up to two megabytes, so those that were scrolled past do not hold up the others.
        _reading?.Cancel();
        _reading = null;
        Moving.Remove(this);
        if (Moving.Count == 0)
        {
            Clock.Stop();
        }

        _picture = null;
        _bitmap = null;
        _image.Source = null;
        _waiting.Opacity = 1;
    }

    private void Restart()
    {
        Stop();
        if (IsLoaded && Address is { } address)
        {
            _reading = new CancellationTokenSource();
            _ = StartAsync(address, _reading.Token);
        }
    }

    private async Task StartAsync(Uri address, CancellationToken stop)
    {
        // A list gives it a size before it is loaded.
        var width = (int)Math.Ceiling((ActualWidth > 0 ? ActualWidth : 72) * XamlRoot.RasterizationScale * Zoomed.Factor);
        MovingPicture picture;
        try
        {
            picture = await ReadAsync(address, width, stop);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or COMException or ArgumentException)
        {
            // The ordinary way tries again later, and knows more kinds of files.
            if (!stop.IsCancellationRequested)
            {
                Trace.TraceWarning($"A sticker could not be read: {ex.GetType().Name}");
                _image.Source = Show.Picture(address, (int)Math.Max(ActualWidth, 72));
                _waiting.Opacity = 0;
            }

            return;
        }

        if (stop.IsCancellationRequested)
        {
            return;
        }

        _picture = picture;
        _bitmap = new WriteableBitmap(picture.Frames[0].Width, picture.Frames[0].Height);
        _shown = -1;
        Draw();
        _image.Source = _bitmap;
        _waiting.Opacity = 0;
        Motion.FadeIn(_image);
        if (picture.Frames.Count > 1 && Motion.CanMove)
        {
            Moving.Add(this);
            Clock.Start();
        }
    }

    private void Draw()
    {
        var at = Environment.TickCount64 % _picture!.Ends[^1];
        var index = Array.FindIndex(_picture.Ends, end => at < end);
        if (index != _shown)
        {
            _shown = index;
            _picture.Frames[index].Pixels.CopyTo(_bitmap!.PixelBuffer);
            _bitmap.Invalidate();
        }
    }
}
