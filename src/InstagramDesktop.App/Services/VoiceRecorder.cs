using System.Buffers.Binary;
using Windows.Devices.Enumeration;
using Windows.Media.Capture;
using Windows.Media.Devices;
using Windows.Media.MediaProperties;
using Windows.Storage;

namespace InstagramDesktop.App.Services;

/// <summary>Records the microphone into a file.</summary>
public sealed partial class VoiceRecorder : IDisposable
{
    private const int SamplesPerSecond = 44100;
    private const int LevelsPerSecond = 10;

    // Even in a quiet room, a real microphone is louder. A virtual one that nothing plays into is not.
    private const double Silence = 0.0001;

    private readonly MediaCapture _capture = new();
    private readonly string _file = FilePicker.NewFile(".wav");

    /// <summary>The microphones that are there now. The first entry follows Windows and has no id.</summary>
    public static async Task<IReadOnlyList<(string Id, string Name)>> ListAsync()
    {
        var found = await DeviceInformation.FindAllAsync(DeviceClass.AudioCapture);
        var usual = found.FirstOrDefault(device => device.Id == MediaDevice.GetDefaultAudioCaptureId(AudioDeviceRole.Default));
        return [("", usual is null ? "Same as Windows" : $"Same as Windows: {usual.Name}"), .. found.Where(device => device.IsEnabled).Select(device => (device.Id, device.Name)).OrderBy(device => device.Name)];
    }

    /// <param name="microphone">One of <see cref="ListAsync"/>. If it is not there, the one that Windows uses takes its place.</param>
    /// <exception cref="UnauthorizedAccessException">Windows does not let apps use the microphone.</exception>
    public async Task StartAsync(string microphone)
    {
        await _capture.InitializeAsync(new MediaCaptureInitializationSettings
        {
            AudioDeviceId = (await ListAsync()).Any(known => known.Id == microphone) ? microphone : "",
            StreamingCaptureMode = StreamingCaptureMode.Audio,
            MediaCategory = MediaCategory.Speech,
        });
        await File.WriteAllBytesAsync(_file, []);
        var profile = MediaEncodingProfile.CreateWav(AudioEncodingQuality.High);
        profile.Audio = AudioEncodingProperties.CreatePcm(SamplesPerSecond, 1, 16);
        await _capture.StartRecordToStorageFileAsync(profile, await StorageFile.GetFileFromPathAsync(_file));
    }

    /// <summary>Finishes the file.</summary>
    /// <returns>The file, its length in seconds, and how loud it is over time from 0 to 1.</returns>
    /// <exception cref="InvalidOperationException">There is no sound in it.</exception>
    public async Task<(string File, double Seconds, IReadOnlyList<double> Loudness)> StopAsync()
    {
        await _capture.StopRecordAsync();
        var levels = Loudness(await File.ReadAllBytesAsync(_file));
        if (!levels.Any(level => level > Silence))
        {
            File.Delete(_file);
            throw new InvalidOperationException("Nothing was recorded.");
        }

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
