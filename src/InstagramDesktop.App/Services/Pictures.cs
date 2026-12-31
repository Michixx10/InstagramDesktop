using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using InstagramDesktop.Core.Creation;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Editing;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Streams;
using Windows.Web.Http;
using Windows.Web.Http.Filters;
using HttpClient = Windows.Web.Http.HttpClient;

namespace InstagramDesktop.App.Services;

/// <summary>A picture in memory. Its pixels are blue, green, red and alpha.</summary>
internal sealed record PixelPicture(byte[] Pixels, int Width, int Height);

/// <summary>A picture that moves.</summary>
/// <param name="Ends">When each of its frames ends, in milliseconds.</param>
internal sealed record MovingPicture(IReadOnlyList<PixelPicture> Frames, long[] Ends);

/// <summary>Reads the photos and videos of a draft, and writes them the way Instagram wants them.</summary>
internal static class Pictures
{
    public static readonly IReadOnlyList<string> PhotoTypes = [".jpg", ".jpeg", ".png", ".webp", ".heic", ".heif", ".avif", ".bmp", ".tif", ".tiff"];
    public static readonly IReadOnlyList<string> VideoTypes = [".mp4", ".mov", ".m4v"];

    /// <summary>How large the page shows a picture.</summary>
    public const int SmallSide = 1080;

    // Instagram keeps no more than this.
    private const int LargestWidth = 1440;

    // This is enough for all frames of nearly every sticker. Of a longer one some are left out.
    private const uint MostStickerBytes = 40_000_000;

    // Windows keeps on the disk what this reads. Instagram still names faces whose address is too old to be asked for again.
    private static readonly HttpClient Kept = new(new HttpBaseProtocolFilter { AllowAutoRedirect = false, AllowUI = false, CookieUsageBehavior = HttpCookieUsageBehavior.NoCookies });

    /// <param name="side">How large the picture for the page is at most.</param>
    /// <param name="cover">Of a video, the second whose frame is its picture.</param>
    /// <exception cref="InstagramException">The file is no photo or video that this PC can read.</exception>
    public static async Task<DraftItem> ReadAsync(string file, int side = SmallSide, double cover = 0)
    {
        var name = Path.GetFileName(file);
        var type = Path.GetExtension(file).ToLowerInvariant();
        try
        {
            if (PhotoTypes.Contains(type))
            {
                using var stream = File.OpenRead(file).AsRandomAccessStream();
                var decoder = await BitmapDecoder.CreateAsync(stream);
                var (width, height) = ((int)decoder.OrientedPixelWidth, (int)decoder.OrientedPixelHeight);
                var small = await DecodeAsync(decoder, Math.Min(1, (double)side / Math.Max(width, height)));
                return new DraftItem(file, isVideo: false, width, height, 0) { Small = small, Picture = ToBitmap(small) };
            }

            if (VideoTypes.Contains(type))
            {
                var source = await StorageFile.GetFileFromPathAsync(file);
                var video = await source.Properties.GetVideoPropertiesAsync();
                var isTurned = video.Orientation is VideoOrientation.Rotate90 or VideoOrientation.Rotate270;
                var (width, height) = ((int)(isTurned ? video.Height : video.Width), (int)(isTurned ? video.Width : video.Height));
                if (width == 0 || height == 0 || video.Duration < TimeSpan.FromSeconds(1))
                {
                    throw new InstagramException($"\u201c{name}\u201d is too short or can't be read.");
                }

                var item = new DraftItem(file, isVideo: true, width, height, video.Duration.TotalSeconds) { Cover = cover };
                await UpdateCoverAsync(item, side);
                return item;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            throw new InstagramException(type is ".heic" or ".heif" or ".avif"
                ? $"\u201c{name}\u201d needs Microsoft's free HEIF or AV1 extension from the Microsoft Store."
                : $"\u201c{name}\u201d can't be read.");
        }

        throw new InstagramException($"Instagram takes photos and MP4 or MOV videos, not \u201c{name}\u201d.");
    }

    /// <summary>Reads every frame of an animated WebP file. Of other files it is the first one.</summary>
    public static async Task<MovingPicture> ReadMovingAsync(byte[] file, int width, CancellationToken stop)
    {
        const string Duration = "/ANMF/FrameDuration";
        using var stream = new MemoryStream(file).AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var transform = ToScale(decoder, Math.Min(1, (double)width / decoder.PixelWidth));
        var count = decoder.DecoderInformation.CodecId == BitmapDecoder.WebpDecoderId ? decoder.FrameCount : 1;
        var step = ((count - 1) / Math.Max(1, MostStickerBytes / (transform.ScaledWidth * transform.ScaledHeight * 4))) + 1;
        List<PixelPicture> frames = [];
        List<long> ends = [];
        long end = 0;
        for (uint i = 0; i < count; i++)
        {
            stop.ThrowIfCancellationRequested();
            var frame = await decoder.GetFrameAsync(i);
            if (i % step == 0)
            {
                var data = await frame.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
                frames.Add(new PixelPicture(data.DetachPixelData(), (int)transform.ScaledWidth, (int)transform.ScaledHeight));
                ends.Add(end);
            }

            // Browsers show frames without a sensible time for a tenth of a second.
            var time = count == 1 ? 0 : (await frame.BitmapProperties.GetPropertiesAsync([Duration])).TryGetValue(Duration, out var value) ? Convert.ToInt64(value.Value) : 0;
            end += time > 10 ? time : 100;
            ends[^1] = end;
        }

        return new MovingPicture(frames, [.. ends]);
    }

    /// <summary>Reads a picture that is shown small, no matter how large it is.</summary>
    /// <param name="side">How long its shorter side becomes.</param>
    /// <exception cref="COMException">There is no connection, no such picture, or it can't be read.</exception>
    public static async Task<SoftwareBitmap> ReadSmallAsync(Uri address, int side)
    {
        using var stream = (await Kept.GetBufferAsync(address)).AsStream().AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var transform = ToScale(decoder, (double)side / Math.Min(decoder.PixelWidth, decoder.PixelHeight));
        return await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
    }

    /// <summary>Shows a photo with its look, seen through the shape of the post.</summary>
    public static void UpdatePhoto(DraftItem item, double ratio)
    {
        var small = item.Small!;
        var area = item.AreaFor(ratio);
        var scale = (double)small.Width / item.Width;
        var changed = small with { Pixels = [.. small.Pixels] };
        item.Look.Apply(changed.Pixels, small.Width, small.Height, new CropArea(area.X * scale, area.Y * scale, area.Width * scale, area.Height * scale));
        item.Picture = ToBitmap(changed);
    }

    /// <summary>The middle of a photo with each of the looks, for choosing one.</summary>
    public static IReadOnlyList<ImageSource> Samples(DraftItem item, int side)
    {
        var small = item.Small!;
        var cut = Math.Min(small.Width, small.Height);
        var pixels = new byte[side * side * 4];
        for (var y = 0; y < side; y++)
        {
            for (var x = 0; x < side; x++)
            {
                var from = (((((small.Height - cut) / 2) + (y * cut / side)) * small.Width) + ((small.Width - cut) / 2) + (x * cut / side)) * 4;
                small.Pixels.AsSpan(from, 4).CopyTo(pixels.AsSpan(((y * side) + x) * 4));
            }
        }

        return [.. PictureLook.Presets.Select(preset =>
        {
            byte[] changed = [.. pixels];
            preset.Look.Apply(changed, side, side);
            return ToBitmap(new PixelPicture(changed, side, side));
        })];
    }

    /// <summary>The photo with its look, as large as a story can show it.</summary>
    public static async Task<ImageSource> LargeAsync(DraftItem item)
    {
        using var stream = File.OpenRead(item.File).AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var large = await DecodeAsync(decoder, Math.Min(1, 1920.0 / Math.Max(item.Width, item.Height)));
        await Task.Run(() => item.Look.Apply(large.Pixels, large.Width, large.Height));
        return ToBitmap(large);
    }

    /// <summary>Shows the frame of a video that the user picked as its cover.</summary>
    public static async Task UpdateCoverAsync(DraftItem item, int side = SmallSide)
    {
        using var frame = await FrameAsync(item, side);
        var picture = new BitmapImage();
        await picture.SetSourceAsync(frame);
        item.Picture = picture;
    }

    /// <summary>Writes the part of a photo that is shared, with its look, and returns the file and its size.</summary>
    public static async Task<(string File, int Width, int Height)> SavePhotoAsync(DraftItem item, double ratio)
    {
        using var stream = File.OpenRead(item.File).AsRandomAccessStream();
        return await SaveAsync(stream, item.AreaFor(ratio), item.Look, item.Width);
    }

    /// <summary>The same for the cover of a video.</summary>
    public static async Task<(string File, int Width, int Height)> SaveCoverAsync(DraftItem item, double ratio)
    {
        using var frame = await FrameAsync(item, item.Height);
        return await SaveAsync(frame, item.AreaFor(ratio), PictureLook.None, item.Width);
    }

    /// <summary>Writes a picture that the app has drawn itself.</summary>
    /// <param name="isSeeThrough">Whether parts of it are, which needs a PNG file.</param>
    public static async Task<string> SaveAsync(PixelPicture picture, bool isSeeThrough = false)
    {
        var file = FilePicker.NewFile(isSeeThrough ? ".png" : ".jpg");
        await File.WriteAllBytesAsync(file, []);
        using var target = await (await StorageFile.GetFileFromPathAsync(file)).OpenAsync(FileAccessMode.ReadWrite);
        var encoder = isSeeThrough
            ? await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, target)
            : await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, target, [new("ImageQuality", new BitmapTypedValue(0.95f, Windows.Foundation.PropertyType.Single))]);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, isSeeThrough ? BitmapAlphaMode.Premultiplied : BitmapAlphaMode.Ignore, (uint)picture.Width, (uint)picture.Height, 96, 96, picture.Pixels);
        await encoder.FlushAsync();
        return file;
    }

    private static async Task<(string File, int Width, int Height)> SaveAsync(IRandomAccessStream source, CropArea area, PictureLook look, int originalWidth)
    {
        var decoder = await BitmapDecoder.CreateAsync(source);

        // A video frame can come in another size than the video.
        var unit = (double)decoder.OrientedPixelWidth / originalWidth;
        var scale = Math.Min(1, LargestWidth / (area.Width * unit));
        var whole = await DecodeAsync(decoder, scale);
        var factor = unit * scale;
        var width = Math.Clamp((int)Math.Round(area.Width * factor), 1, whole.Width);
        var height = Math.Clamp((int)Math.Round(area.Height * factor), 1, whole.Height);
        var left = Math.Clamp((int)Math.Round(area.X * factor), 0, whole.Width - width);
        var top = Math.Clamp((int)Math.Round(area.Y * factor), 0, whole.Height - height);
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            System.Buffer.BlockCopy(whole.Pixels, (((top + y) * whole.Width) + left) * 4, pixels, y * width * 4, width * 4);
        }

        await Task.Run(() => look.Apply(pixels, width, height));
        return (await SaveAsync(new PixelPicture(pixels, width, height)), width, height);
    }

    // The size is given as the camera stored it, which can lie on its side.
    private static BitmapTransform ToScale(BitmapDecoder decoder, double scale) => new()
    {
        ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * scale)),
        ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * scale)),
        InterpolationMode = BitmapInterpolationMode.Fant,
    };

    private static async Task<PixelPicture> DecodeAsync(BitmapDecoder decoder, double scale)
    {
        var transform = ToScale(decoder, scale);
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
        var pixels = data.DetachPixelData();
        var isTurned = decoder.OrientedPixelWidth != decoder.PixelWidth;

        // A JPEG has no transparency, so what is see-through turns white.
        await Task.Run(() =>
        {
            for (var i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i + 3] is < 255 and var alpha)
                {
                    pixels[i] += (byte)(255 - alpha);
                    pixels[i + 1] += (byte)(255 - alpha);
                    pixels[i + 2] += (byte)(255 - alpha);
                    pixels[i + 3] = 255;
                }
            }
        });
        return new PixelPicture(pixels, (int)(isTurned ? transform.ScaledHeight : transform.ScaledWidth), (int)(isTurned ? transform.ScaledWidth : transform.ScaledHeight));
    }

    private static async Task<IRandomAccessStream> FrameAsync(DraftItem item, int height)
    {
        var composition = new MediaComposition();
        composition.Clips.Add(await MediaClip.CreateFromFileAsync(await StorageFile.GetFileFromPathAsync(item.File)));
        var size = Math.Min(1, (double)height / item.Height);

        // The last frame has no picture after it.
        var at = TimeSpan.FromSeconds(Math.Clamp(item.Cover, 0, item.Seconds - 0.1));
        return await composition.GetThumbnailAsync(at, (int)Math.Round(item.Width * size), (int)Math.Round(item.Height * size), VideoFramePrecision.NearestFrame);
    }

    private static WriteableBitmap ToBitmap(PixelPicture picture)
    {
        var bitmap = new WriteableBitmap(picture.Width, picture.Height);
        using var target = bitmap.PixelBuffer.AsStream();
        target.Write(picture.Pixels);
        return bitmap;
    }
}
