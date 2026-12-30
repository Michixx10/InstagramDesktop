namespace InstagramDesktop.Core.Configuration;

/// <summary>Sums with colours that are written as 0xRRGGBB.</summary>
public static class Rgb
{
    public const uint White = 0xFFFFFF;
    public const uint Black = 0x0C1014;

    /// <param name="part">How much of the other one there is, from 0 to 1.</param>
    public static uint Mix(uint color, uint other, double part)
    {
        uint Channel(int shift) => (uint)Math.Round((((color >> shift) & 0xFF) * (1 - part)) + (((other >> shift) & 0xFF) * part)) << shift;
        return Channel(16) | Channel(8) | Channel(0);
    }

    /// <summary>How well one can be read on the other, from 1 to 21, the way WCAG measures it. Text needs 4.5.</summary>
    public static double Contrast(uint a, uint b) => (Math.Max(Light(a), Light(b)) + 0.05) / (Math.Min(Light(a), Light(b)) + 0.05);

    /// <summary>White or nearly black, whichever is easier to read there.</summary>
    public static uint On(uint background) => Contrast(White, background) >= Contrast(Black, background) ? White : Black;

    /// <summary>Whether a picture is only a shape in one colour, such as most icons.</summary>
    /// <param name="pixels">Blue, green, red and alpha.</param>
    public static bool IsShape(ReadOnlySpan<byte> pixels)
    {
        const int Near = 40;
        var hasHole = false;
        var first = -1;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            hasHole |= pixels[i + 3] < 32;
            if (pixels[i + 3] < 224)
            {
                // The edge of a shape is mixed with what is behind it.
                continue;
            }

            first = first < 0 ? i : first;
            if (Math.Abs(pixels[i] - pixels[first]) > Near || Math.Abs(pixels[i + 1] - pixels[first + 1]) > Near || Math.Abs(pixels[i + 2] - pixels[first + 2]) > Near)
            {
                return false;
            }
        }

        return hasHole && first >= 0;
    }

    private static double Light(uint color) => (0.2126 * Part(color >> 16)) + (0.7152 * Part(color >> 8)) + (0.0722 * Part(color));

    private static double Part(uint value)
    {
        var part = (value & 0xFF) / 255.0;
        return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
    }
}
