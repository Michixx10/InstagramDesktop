using System.Net.Http;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using InstagramDesktop.App.Services;
using InstagramDesktop.Core.Configuration;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;

namespace InstagramDesktop.App.Controls;

/// <summary>Icons that users bring along for the tabs. Each is a small picture beside their theme.</summary>
internal static class PictureIcons
{
    // The app shows them with 24, on a display that can be four times as sharp.
    private const int Side = 96;
    private const int Largest = 5_000_000;

    private static readonly HttpClient Http = CreateClient();
    private static readonly Dictionary<string, Task<bool>> s_shapes = [];

    /// <summary>A shape in one colour takes the colour of the tabs. Any other picture keeps its own.</summary>
    public static IconElement Create(string path)
    {
        var icon = new BitmapIcon { Width = 24, Height = 24, UriSource = new Uri(path) };
        _ = ShowColorsAsync(icon, path);
        return icon;
    }

    /// <summary>Fetches a picture that the user has a link to. Only the app does this, and only once: a theme never loads anything.</summary>
    /// <exception cref="InstagramException">It says what is wrong with the link.</exception>
    public static async Task<byte[]> DownloadAsync(string link)
    {
        if (!Uri.TryCreate(link.Trim(), UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps)
        {
            throw new InstagramException("The link has to start with https://.");
        }

        try
        {
            using var answer = await Http.GetAsync(address);
            answer.EnsureSuccessStatusCode();
            return answer.Content.Headers.ContentType?.MediaType == "text/html"
                ? throw new InstagramException("This link opens a page, not a picture. Press the picture there with the right mouse button and copy its address.")
                : await answer.Content.ReadAsByteArrayAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            throw new InstagramException("This link could not be opened.");
        }
    }

    /// <summary>Writes a picture as a small file without anything but its pixels.</summary>
    /// <param name="stage">Something on screen that a drawing can be put on for a moment. Nobody has to see it.</param>
    /// <exception cref="InstagramException">It is no picture that this PC can read.</exception>
    public static async Task<string> SaveAsync(byte[] file, Panel stage)
    {
        try
        {
            using var stream = new MemoryStream(file).AsRandomAccessStream();
            return await Pictures.SaveAsync(IsDrawing(file) ? await DrawAsync(stream, stage) : await ReadAsync(stream), isSeeThrough: true);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            throw new InstagramException("This picture can't be read.");
        }
    }

    private static async Task ShowColorsAsync(BitmapIcon icon, string path)
    {
        if (!s_shapes.TryGetValue(path, out var isShape))
        {
            s_shapes[path] = isShape = IsShapeAsync(path);
        }

        icon.ShowAsMonochrome = await isShape;
    }

    private static async Task<bool> IsShapeAsync(string path)
    {
        try
        {
            using var stream = File.OpenRead(path).AsRandomAccessStream();
            return Rgb.IsShape((await ReadAsync(stream)).Pixels);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or ArgumentException)
        {
            return false;
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler { UseCookies = false }) { MaxResponseContentBufferSize = Largest, Timeout = TimeSpan.FromSeconds(20) };

        // Some servers refuse a visitor without any name.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("InstagramDesktop");
        return client;
    }

    /// <summary>Whether it is an SVG file, which is text.</summary>
    private static bool IsDrawing(byte[] file) => Encoding.UTF8.GetString(file, 0, Math.Min(file.Length, 2000)).Contains("<svg", StringComparison.OrdinalIgnoreCase);

    private static async Task<PixelPicture> ReadAsync(Windows.Storage.Streams.IRandomAccessStream stream)
    {
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var scale = Math.Min(1, (double)Side / Math.Max(decoder.PixelWidth, decoder.PixelHeight));
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * scale)),
            ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * scale)),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.ColorManageToSRgb);
        return new PixelPicture(data.DetachPixelData(), (int)transform.ScaledWidth, (int)transform.ScaledHeight);
    }

    private static async Task<PixelPicture> DrawAsync(Windows.Storage.Streams.IRandomAccessStream stream, Panel stage)
    {
        var drawing = new SvgImageSource { RasterizePixelWidth = Side, RasterizePixelHeight = Side };
        if (await drawing.SetSourceAsync(stream) != SvgImageSourceLoadStatus.Success)
        {
            throw new InstagramException("This drawing can't be read. Try the same icon as a PNG.");
        }

        var image = new Image { Width = Side, Height = Side, Source = drawing };
        stage.Children.Add(image);
        try
        {
            // It is not there before Windows has drawn the next frames, and nothing says when.
            for (var tries = 0; tries < 20; tries++)
            {
                await Task.Delay(50);
                var drawn = new RenderTargetBitmap();
                await drawn.RenderAsync(image, Side, Side);
                var pixels = (await drawn.GetPixelsAsync()).ToArray();
                if (pixels.Any(value => value != 0))
                {
                    return new PixelPicture(pixels, drawn.PixelWidth, drawn.PixelHeight);
                }
            }

            throw new InstagramException("This drawing can't be read. Try the same icon as a PNG.");
        }
        finally
        {
            stage.Children.Remove(image);
        }
    }
}
