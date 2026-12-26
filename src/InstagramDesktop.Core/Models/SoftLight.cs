namespace InstagramDesktop.Core.Models;

/// <summary>Turns a tiny picture into a larger one without any edges, only soft colour.</summary>
public static class SoftLight
{
    /// <summary>Width and height of the tiny picture.</summary>
    public const int From = 6;

    /// <summary>Width and height of the soft one.</summary>
    public const int To = 48;

    // Averages are greyer than the picture feels.
    private const double Saturation = 1.5;

    /// <param name="small">Four bytes for each pixel: blue, green, red and one that is not used.</param>
    /// <returns>The same format, with nothing see-through.</returns>
    public static byte[] Spread(ReadOnlySpan<byte> small)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(small.Length, From * From * 4);
        var large = new byte[To * To * 4];
        Span<double> color = stackalloc double[3];
        for (var y = 0; y < To; y++)
        {
            var (row, down) = Place(y);
            for (var x = 0; x < To; x++)
            {
                var (column, right) = Place(x);
                color.Clear();
                for (var i = -1; i <= 2; i++)
                {
                    for (var j = -1; j <= 2; j++)
                    {
                        var share = Weight(i - down) * Weight(j - right);
                        var from = ((Math.Clamp(row + i, 0, From - 1) * From) + Math.Clamp(column + j, 0, From - 1)) * 4;
                        for (var c = 0; c < 3; c++)
                        {
                            color[c] += share * small[from + c];
                        }
                    }
                }

                var grey = (color[0] * 0.11) + (color[1] * 0.59) + (color[2] * 0.3);
                var to = ((y * To) + x) * 4;
                for (var c = 0; c < 3; c++)
                {
                    large[to + c] = (byte)Math.Clamp(grey + ((color[c] - grey) * Saturation), 0, 255);
                }

                large[to + 3] = 255;
            }
        }

        return large;
    }

    private static (int Whole, double Fraction) Place(int position)
    {
        var place = ((position + 0.5) * From / To) - 0.5;
        var whole = (int)Math.Floor(place);
        return (whole, place - whole);
    }

    /// <summary>The cubic B-spline, which has no visible corners.</summary>
    private static double Weight(double distance) => Math.Abs(distance) switch
    {
        < 1 and var d => (2.0 / 3) - (d * d) + (d * d * d / 2),
        < 2 and var d => (2 - d) * (2 - d) * (2 - d) / 6,
        _ => 0,
    };
}
