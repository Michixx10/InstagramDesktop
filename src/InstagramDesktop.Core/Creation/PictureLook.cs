namespace InstagramDesktop.Core.Creation;

/// <summary>How a photo is changed before it is shared. Every value goes from -1 to 1, or from 0 to 1 for the last two, and 0 changes nothing.</summary>
public sealed record PictureLook(
    double Brightness = 0,
    double Contrast = 0,
    double Saturation = 0,
    double Warmth = 0,
    double Fade = 0,
    double Vignette = 0)
{
    public static readonly PictureLook None = new();

    public static IReadOnlyList<(string Name, PictureLook Look)> Presets { get; } =
    [
        ("Original", None),
        ("Vivid", new(0.04, 0.18, 0.35)),
        ("Golden", new(0.06, 0.05, 0.12, 0.45)),
        ("Crisp", new(0.06, 0.22, -0.05, -0.12)),
        ("Dusk", new(-0.06, 0.12, 0.1, 0.25, 0.15, 0.35)),
        ("Coast", new(0.08, 0.02, 0.05, -0.4, 0.1)),
        ("Film", new(0.02, 0.1, -0.18, 0.15, 0.4, 0.15)),
        ("Soft", new(0.12, -0.15, -0.08, 0.08, 0.2)),
        ("Mono", new(0.02, 0.12, -1)),
        ("Noir", new(-0.06, 0.4, -1, 0, 0, 0.45)),
    ];

    /// <summary>Changes a picture whose pixels are blue, green, red and alpha.</summary>
    /// <param name="shown">The part of it that is seen, which the vignette surrounds. Null for all of it.</param>
    public void Apply(byte[] pixels, int width, int height, CropArea? shown = null)
    {
        if (this == None)
        {
            return;
        }

        var area = shown ?? new CropArea(0, 0, width, height);
        var blue = Curve(-Warmth);
        var green = Curve(0);
        var red = Curve(Warmth);
        var saturation = 1 + Saturation;
        Parallel.For(0, height, y =>
        {
            var down = ((y + 0.5 - area.Y) / area.Height) - 0.5;
            for (var x = 0; x < width; x++)
            {
                var i = ((y * width) + x) * 4;
                var gray = (pixels[i] * 0.114) + (pixels[i + 1] * 0.587) + (pixels[i + 2] * 0.299);
                var across = ((x + 0.5 - area.X) / area.Width) - 0.5;

                // Nothing in the middle, everything in the corners.
                var light = Vignette > 0 ? 1 - (Vignette * Math.Clamp((((across * across) + (down * down)) * 2.6) - 0.3, 0, 1)) : 1;
                pixels[i] = Mix(pixels[i], blue);
                pixels[i + 1] = Mix(pixels[i + 1], green);
                pixels[i + 2] = Mix(pixels[i + 2], red);

                byte Mix(byte color, double[] curve) => (byte)((curve[(int)Math.Clamp(gray + ((color - gray) * saturation), 0, 255)] * light) + 0.5);
            }
        });
    }

    /// <summary>What each brightness of one colour turns into.</summary>
    private double[] Curve(double warmth)
    {
        var curve = new double[256];
        for (var i = 0; i < curve.Length; i++)
        {
            var value = (((i / 255.0) - 0.5) * (1 + Contrast)) + 0.5 + (Brightness * 0.4) + (warmth * 0.12);

            // A fade lifts the shadows and lowers the lights.
            value = (Math.Clamp(value, 0, 1) * (1 - (Fade * 0.3))) + (Fade * 0.18);
            curve[i] = value * 255;
        }

        return curve;
    }
}
