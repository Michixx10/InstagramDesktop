namespace InstagramDesktop.Core.Creation;

/// <summary>The part of a photo or video that is shared, in its own pixels.</summary>
public readonly record struct CropArea(double X, double Y, double Width, double Height)
{
    /// <summary>The narrowest and widest shapes that Instagram takes for a photo.</summary>
    public const double Tallest = 0.75;
    public const double Widest = 1.91;

    /// <summary>The narrowest shape for a video, which is a full phone screen.</summary>
    public const double FullScreen = 9.0 / 16;

    /// <summary>The largest area of a shape that fits, made smaller by the zoom and kept inside.</summary>
    /// <param name="ratio">Width divided by height.</param>
    /// <param name="centerX">Where the middle is, from 0 to 1.</param>
    public static CropArea Of(double width, double height, double ratio, double zoom, double centerX, double centerY)
    {
        var isWider = width / height > ratio;
        var areaWidth = (isWider ? height * ratio : width) / Math.Max(zoom, 1);
        var areaHeight = (isWider ? height : width / ratio) / Math.Max(zoom, 1);
        return new(
            Math.Clamp((centerX * width) - (areaWidth / 2), 0, width - areaWidth),
            Math.Clamp((centerY * height) - (areaHeight / 2), 0, height - areaHeight),
            areaWidth,
            areaHeight);
    }

    /// <summary>The shape that is closest to the original and that Instagram takes.</summary>
    public static double ClosestRatio(double width, double height, bool isVideo) =>
        Math.Clamp(width / height, isVideo ? FullScreen : Tallest, Widest);

    /// <summary>Whether everything is shared. A pixel less makes no difference.</summary>
    public bool IsWhole(double width, double height) => width - Width < 1 && height - Height < 1;

    /// <summary>Whole even numbers, which video needs.</summary>
    public (int X, int Y, int Width, int Height) ForVideo() => ((int)X, (int)Y, (int)Width / 2 * 2, (int)Height / 2 * 2);
}
