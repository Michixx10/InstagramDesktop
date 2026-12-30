using System.Runtime.InteropServices.WindowsRuntime;
using InstagramDesktop.Core.Creation;
using Windows.Devices.Enumeration;
using Windows.Media;
using Windows.Media.Capture;
using Windows.Media.Devices;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage.Streams;

namespace InstagramDesktop.App.Services;

/// <summary>Records the microphone, and can be listened to meanwhile.</summary>
public sealed partial class VoiceRecorder : IDisposable
{
    private const string CanBeRaw = "System.Devices.AudioDevice.RawProcessingSupported";

    // Even in a quiet room, a real microphone is louder. A virtual one that nothing plays into is not.
    private const double Silence = 0.0001;

    private readonly MediaCapture _capture = new();
    private readonly InMemoryRandomAccessStream _heard = new();
    private readonly VoiceSound _sound = new();
    private Task<double?> _listening = Task.FromResult<double?>(null);
    private ulong _read;

    /// <summary>What Windows calls the microphone that is used.</summary>
    public string Microphone { get; private set; } = "";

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
        var found = await DeviceInformation.FindAllAsync(MediaDevice.GetAudioCaptureSelector(), [CanBeRaw]);
        var device = found.FirstOrDefault(device => device.Id == microphone) ?? found.FirstOrDefault(device => device.Id == MediaDevice.GetDefaultAudioCaptureId(AudioDeviceRole.Default));
        Microphone = device?.Name ?? "";
        await _capture.InitializeAsync(new MediaCaptureInitializationSettings
        {
            AudioDeviceId = device?.Id ?? "",

            // The noise filters of some sound drivers take a voice for noise, and nothing but the room is left.
            AudioProcessing = device?.Properties.GetValueOrDefault(CanBeRaw) is true ? AudioProcessing.Raw : AudioProcessing.Default,
            StreamingCaptureMode = StreamingCaptureMode.Audio,
            MediaCategory = MediaCategory.Speech,
        });
        var profile = MediaEncodingProfile.CreateWav(AudioEncodingQuality.High);
        profile.Audio = AudioEncodingProperties.CreatePcm(VoiceSound.SamplesPerSecond, 1, 16);
        await _capture.StartRecordToStreamAsync(profile, _heard);
    }

    /// <summary>Takes in what was heard since the last time.</summary>
    /// <returns>How loud it was from 0 to 1, or null if nothing new has come.</returns>
    public Task<double?> ListenAsync() => _listening = ListenAfterAsync(_listening);

    /// <summary>Finishes the recording.</summary>
    /// <returns>Its file, its length in seconds, and how loud it is over time from 0 to 1.</returns>
    /// <exception cref="InvalidOperationException">There is no sound in it.</exception>
    public async Task<(string File, double Seconds, IReadOnlyList<double> Loudness)> StopAsync()
    {
        await _capture.StopRecordAsync();
        await ListenAsync();
        var (wav, levels) = await Task.Run(_sound.Finish);
        if (!levels.Any(level => level > Silence))
        {
            throw new InvalidOperationException("Nothing was recorded.");
        }

        // Phones draw the waves as high as this says. A voice is mostly far below the loudest sound there can be, and would be a flat line.
        return (await CompressAsync(wav), (double)levels.Count / VoiceSound.LevelsPerSecond, [.. levels.Select(Math.Sqrt)]);
    }

    /// <summary>Makes a file of a WAV sound that is a seventh of its size, so a long message does not take long to send.</summary>
    internal static async Task<string> CompressAsync(byte[] wav)
    {
        var file = FilePicker.NewFile(".m4a");
        var profile = MediaEncodingProfile.CreateM4a(AudioEncodingQuality.Low);
        profile.Audio = AudioEncodingProperties.CreateAac(VoiceSound.SamplesPerSecond, 1, 96_000);
        using var source = new MemoryStream(wav).AsRandomAccessStream();
        using var target = File.Create(file).AsRandomAccessStream();
        var work = await new MediaTranscoder().PrepareStreamTranscodeAsync(source, target, profile);
        if (!work.CanTranscode)
        {
            throw new InvalidOperationException($"The recording could not be compressed: {work.FailureReason}.");
        }

        await work.TranscodeAsync();
        return file;
    }

    /// <summary>Stops without keeping anything.</summary>
    public async Task CancelAsync()
    {
        await _capture.StopRecordAsync();
        await _listening;
    }

    public void Dispose()
    {
        _capture.Dispose();
        _heard.Dispose();
    }

    private async Task<double?> ListenAfterAsync(Task last)
    {
        await last;
        var size = _heard.Size;
        if (size <= _read)
        {
            return null;
        }

        using var part = _heard.GetInputStreamAt(_read);
        var sound = (await part.ReadAsync(new Windows.Storage.Streams.Buffer((uint)(size - _read)), (uint)(size - _read), InputStreamOptions.None)).ToArray();
        var start = 0;
        if (_read == 0)
        {
            // It is written as a WAV file, whose sound starts after this word and a number.
            start = sound.AsSpan().IndexOf("data"u8) + 8;
            if (start < 8 || start > sound.Length)
            {
                return null;
            }
        }

        // Half a sample waits for its other half.
        var whole = start + ((sound.Length - start) / 2 * 2);
        _read += (ulong)whole;
        return _sound.Add(sound.AsSpan(start..whole));
    }
}
