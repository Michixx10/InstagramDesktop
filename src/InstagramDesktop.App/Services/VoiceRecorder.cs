using System.Buffers.Binary;
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.Storage;

namespace InstagramDesktop.App.Services;

/// <summary>Records the microphone into a file.</summary>
public sealed partial class VoiceRecorder : IDisposable
{
    private const int SamplesPerSecond = 44100;
    private const int LevelsPerSecond = 10;

    private readonly MediaCapture _capture = new();
    private readonly string _file = FilePicker.NewFile(".wav");

    /// <exception cref="UnauthorizedAccessException">Windows does not let apps use the microphone.</exception>
    public async Task StartAsync()
    {
        await _capture.InitializeAsync(new MediaCaptureInitializationSettings { StreamingCaptureMode = StreamingCaptureMode.Audio, MediaCategory = MediaCategory.Speech });
        await File.WriteAllBytesAsync(_file, []);
        var profile = MediaEncodingProfile.CreateWav(AudioEncodingQuality.High);
        profile.Audio = AudioEncodingProperties.CreatePcm(SamplesPerSecond, 1, 16);
        await _capture.StartRecordToStorageFileAsync(profile, await StorageFile.GetFileFromPathAsync(_file));
    }

    /// <summary>Finishes the file.</summary>
    /// <returns>The file, its length in seconds, and how loud it is over time from 0 to 1.</returns>
    public async Task<(string File, double Seconds, IReadOnlyList<double> Loudness)> StopAsync()
    {
        await _capture.StopRecordAsync();
        var levels = Loudness(await File.ReadAllBytesAsync(_file));
        return (_file, (double)levels.Count / LevelsPerSecond, levels);
    }

    /// <summary>Stops without keeping anything.</summary>
    public async Task CancelAsync()
    {
        try
        {
            await _capture.StopRecordAsync();
        }
        finally
        {
            File.Delete(_file);
        }
    }

    public void Dispose() => _capture.Dispose();

    /// <summary>Reads the loudest sample of each tenth of a second from a WAV file with one 16-bit channel.</summary>
    internal static IReadOnlyList<double> Loudness(ReadOnlySpan<byte> wav)
    {
        var start = wav.IndexOf("data"u8);
        List<double> levels = [];
        for (var at = start < 0 ? wav.Length : start + 8; at < wav.Length; at += SamplesPerSecond / LevelsPerSecond * 2)
        {
            var part = wav[at..Math.Min(wav.Length, at + (SamplesPerSecond / LevelsPerSecond * 2))];
            var peak = 0;
            for (var i = 0; i + 1 < part.Length; i += 2)
            {
                peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(part[i..])));
            }

            levels.Add(peak / 32768d);
        }

        return levels;
    }
}
