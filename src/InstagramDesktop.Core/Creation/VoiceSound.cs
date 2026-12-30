using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace InstagramDesktop.Core.Creation;

/// <summary>
/// Makes a voice message of what a microphone hears. The sound comes as the microphone gives it, because the filters of
/// some sound drivers take a voice for noise and leave only the room. What has to be done to it happens here, at the end,
/// when all of it is known.
/// </summary>
public sealed class VoiceSound
{
    public const int SamplesPerSecond = 44100;
    public const int LevelsPerSecond = 10;

    // Below this is no voice, only hum, and the slow drift of a microphone that was just switched on.
    private const double LowestPitch = 80;

    // A quiet voice becomes this loud, but a quiet room does not become a storm. With this limit, a voice is as loud as from Instagram's website.
    private const double Goal = 0.5;
    private const double MostGain = 12;

    // Switching a microphone on makes a click.
    private const int FadeIn = SamplesPerSecond / 4;

    // Two in a row. When a microphone is switched on, it swings as far as it can and needs more than a second to settle. One soft filter leaves as much of that as there is voice.
    private readonly LowCut[] _lowCuts = [new(0.541), new(1.307)];

    // shortcut: a recording stays in memory, 5 MB a minute. Write it to a file as it grows if someone records for hours.
    private readonly List<short> _samples = [];

    /// <summary>Takes the next piece of sound: one channel with 16 bits.</summary>
    /// <returns>How loud it is, from 0 to 1.</returns>
    public double Add(ReadOnlySpan<byte> sound)
    {
        var loudest = 0;
        for (var i = 0; i + 1 < sound.Length; i += 2)
        {
            var sample = BinaryPrimitives.ReadInt16LittleEndian(sound[i..]);
            var filtered = _lowCuts.Aggregate((double)sample, (value, cut) => cut.Next(value));
            loudest = Math.Max(loudest, Math.Abs((int)ToSample(filtered * Fade(_samples.Count))));
            _samples.Add(ToSample(filtered));
        }

        return loudest / 32768d;
    }

    /// <summary>All of it as a WAV file, without the noise of the microphone and loud enough to be heard well.</summary>
    /// <returns>The file, and how loud each tenth of a second is from 0 to 1. Nothing is louder than 0 if the microphone gave no sound at all.</returns>
    public (byte[] Wav, IReadOnlyList<double> Loudness) Finish()
    {
        var sound = NoiseFilter.Clean([.. _samples.Select(sample => (double)sample)]);
        for (var i = 0; i < Math.Min(FadeIn, sound.Length); i++)
        {
            sound[i] *= Fade(i);
        }

        var levels = sound.Chunk(SamplesPerSecond / LevelsPerSecond).Select(part => Math.Min(part.Max(Math.Abs) / 32768, 1)).ToArray();

        // Not the very loudest, which can be the click of the mouse.
        var voice = levels.Length == 0 ? 0 : levels.Order().ElementAt(levels.Length * 9 / 10);
        var gain = voice == 0 ? 1 : Math.Clamp(Goal / voice, 1, MostGain);
        var wav = new byte[44 + (sound.Length * 2)];
        WriteHeader(wav);
        var target = MemoryMarshal.Cast<byte, short>(wav.AsSpan(44));
        for (var i = 0; i < target.Length; i++)
        {
            target[i] = ToSample(sound[i] * gain);
        }

        return (wav, [.. levels.Select(level => Math.Min(level * gain, 1))]);
    }

    /// <summary>The heights of the bars that show a recording, from 0 to 1. They are made the way Instagram's website does it: the quietest part is a dot, and the loudest fills the height.</summary>
    public static double[] Bars(IReadOnlyList<double> loudness, int count)
    {
        if (loudness.Count == 0)
        {
            return new double[count];
        }

        double[] bars = [.. Enumerable.Range(0, count).Select(bar =>
        {
            if (loudness.Count >= count)
            {
                var from = bar * loudness.Count / count;
                return loudness.Skip(from).Take(((bar + 1) * loudness.Count / count) - from).Average();
            }

            // A short recording has fewer moments than there are bars.
            var at = (double)bar / (count - 1) * (loudness.Count - 1);
            var (left, right) = (loudness[(int)at], loudness[(int)Math.Ceiling(at)]);
            return left + ((right - left) * (at - (int)at));
        })];
        var (least, most) = (bars.Min(), bars.Max());
        return most > least ? [.. bars.Select(bar => (bar - least) / (most - least))] : bars;
    }

    private static double Fade(int sample) => Math.Min(1, (double)sample / FadeIn);

    private static short ToSample(double value) => (short)Math.Clamp(Math.Round(value), short.MinValue, short.MaxValue);

    private static void WriteHeader(Span<byte> wav)
    {
        "RIFF"u8.CopyTo(wav);
        BinaryPrimitives.WriteInt32LittleEndian(wav[4..], wav.Length - 8);
        "WAVEfmt "u8.CopyTo(wav[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(wav[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(wav[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(wav[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(wav[24..], SamplesPerSecond);
        BinaryPrimitives.WriteInt32LittleEndian(wav[28..], SamplesPerSecond * 2);
        BinaryPrimitives.WriteInt16LittleEndian(wav[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(wav[34..], 16);
        "data"u8.CopyTo(wav[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(wav[40..], wav.Length - 44);
    }

    /// <summary>Takes out what is lower than a voice. Two of them with the right sharpness make a fourth order Butterworth filter.</summary>
    private sealed class LowCut
    {
        private readonly double _now, _before, _after1, _after2;
        private double _in1, _in2, _out1, _out2;
        private bool _hasStarted;

        public LowCut(double sharpness)
        {
            var turn = 2 * Math.PI * LowestPitch / SamplesPerSecond;
            var width = Math.Sin(turn) / (2 * sharpness);
            _now = (1 + Math.Cos(turn)) / 2 / (1 + width);
            _before = -2 * _now;
            _after1 = -2 * Math.Cos(turn) / (1 + width);
            _after2 = (1 - width) / (1 + width);
        }

        public double Next(double value)
        {
            if (!_hasStarted)
            {
                // As if it had been like this for long, so the first sample is no jump.
                (_in1, _in2, _hasStarted) = (value, value, true);
            }

            var result = (_now * value) + (_before * _in1) + (_now * _in2) - (_after1 * _out1) - (_after2 * _out2);
            (_in2, _in1, _out2, _out1) = (_in1, value, _out1, result);
            return result;
        }
    }
}
