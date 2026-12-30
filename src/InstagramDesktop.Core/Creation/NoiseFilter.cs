using System.Numerics;

namespace InstagramDesktop.Core.Creation;

/// <summary>
/// Takes the steady hiss and hum of a microphone out of a recording. It learns them from the quiet moments of each pitch,
/// and lets through what is louder than that (a Wiener filter in two steps). The voice itself stays as it is.
/// </summary>
internal static class NoiseFilter
{
    // 23 ms, in which a voice hardly changes. Each piece overlaps half of the next one.
    private const int Size = 1024;
    private const int Step = Size / 2;
    private const int Pitches = Step + 1;

    // How many pieces make one moment, and the share of moments that has nothing but noise at some pitch.
    private const int Moment = 4;
    private const double Quiet = 0.15;

    // The quiet moments have less than the usual noise, and single peaks of it would sound like water.
    private const double Margin = 3;

    // A little stays. Complete silence between words sounds as if the call broke off.
    private const double Least = 0.1;

    // How much of the last piece counts, so nothing flickers.
    private const double Memory = 0.98;

    // A long steady note is no noise. Together with the margin, this keeps nearly all of it: the filter only lets go of what is less than 4 times as strong as the noise.
    private const double Below = 0.03;

    private static readonly double[] Window = [.. Enumerable.Range(0, Size).Select(i => Math.Sin(Math.PI * i / Size))];
    private static readonly Complex[] Turns = [.. Enumerable.Range(0, Step).Select(i => Complex.FromPolarCoordinates(1, -2 * Math.PI * i / Size))];

    // shortcut: one noise for the whole recording. Learn it again every few seconds if people record beside things that switch on and off.
    public static double[] Clean(double[] sound)
    {
        var result = new double[sound.Length];
        var pieces = (sound.Length / Step) + 2;
        var noise = Learn(sound, pieces);
        var piece = new Complex[Size];
        var before = new double[Pitches];
        for (var number = 0; number < pieces; number++)
        {
            var start = Read(sound, number, piece);
            for (var pitch = 0; pitch < Pitches; pitch++)
            {
                var loudness = Power(piece[pitch]) / noise[pitch];
                var expected = (Memory * before[pitch]) + ((1 - Memory) * Math.Max(loudness - 1, 0));
                var first = expected / (1 + expected);

                // The second step knows this piece and not only the last one, so the start of a word is not cut off.
                before[pitch] = first * first * loudness;
                var share = Math.Max(before[pitch] / (1 + before[pitch]), Least);
                piece[pitch] *= share;
                if (pitch is > 0 and < Step)
                {
                    piece[Size - pitch] *= share;
                }
            }

            // Backwards, it is the same with every angle turned around. Only the real part counts.
            Conjugate(piece);
            Transform(piece);
            for (var i = Math.Max(0, -start); i < Size && start + i < result.Length; i++)
            {
                result[start + i] += piece[i].Real / Size * Window[i];
            }
        }

        return result;
    }

    /// <summary>How strong the noise is at each pitch.</summary>
    private static double[] Learn(double[] sound, int pieces)
    {
        // The first and the last one are half empty.
        var moments = new float[Math.Max(1, (pieces - 2) / Moment)][];
        var piece = new Complex[Size];
        for (var number = 0; number < moments.Length; number++)
        {
            var moment = moments[number] = new float[Pitches];
            for (var part = 0; part < Moment; part++)
            {
                Read(sound, 1 + (number * Moment) + part, piece);
                for (var pitch = 0; pitch < Pitches; pitch++)
                {
                    moment[pitch] += (float)Power(piece[pitch]) / Moment;
                }
            }
        }

        var noise = Enumerable.Range(0, Pitches).Select(pitch => (double)moments.Select(moment => moment[pitch]).Order().ElementAt((int)(moments.Length * Quiet))).ToArray();
        var voice = moments.Select(moment => moment.Sum(power => (double)power)).Order().ElementAt(moments.Length * 9 / 10);
        var most = Math.Min(1, Below * voice / Math.Max(noise.Sum(), double.Epsilon));
        return [.. noise.Select(power => Math.Max(power * most * Margin, 1e-9))];
    }

    /// <summary>Gets the pitches of one piece, and gives back where it starts.</summary>
    private static int Read(double[] sound, int number, Complex[] piece)
    {
        var start = (number - 1) * Step;
        for (var i = 0; i < Size; i++)
        {
            piece[i] = start + i >= 0 && start + i < sound.Length ? sound[start + i] * Window[i] : 0;
        }

        Transform(piece);
        return start;
    }

    private static double Power(Complex value) => (value.Real * value.Real) + (value.Imaginary * value.Imaginary);

    private static void Conjugate(Complex[] piece)
    {
        for (var i = 0; i < piece.Length; i++)
        {
            piece[i] = Complex.Conjugate(piece[i]);
        }
    }

    /// <summary>The fast Fourier transform.</summary>
    private static void Transform(Complex[] piece)
    {
        for (int i = 1, other = 0; i < Size; i++)
        {
            var bit = Step;
            for (; (other & bit) != 0; bit >>= 1)
            {
                other ^= bit;
            }

            other ^= bit;
            if (i < other)
            {
                (piece[i], piece[other]) = (piece[other], piece[i]);
            }
        }

        for (var half = 1; half < Size; half *= 2)
        {
            for (var start = 0; start < Size; start += half * 2)
            {
                for (var i = start; i < start + half; i++)
                {
                    var turned = piece[i + half] * Turns[(i - start) * (Step / half)];
                    (piece[i], piece[i + half]) = (piece[i] + turned, piece[i] - turned);
                }
            }
        }
    }
}
