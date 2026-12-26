using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using InstagramDesktop.Core.Configuration;

namespace InstagramDesktop.Infrastructure.Settings;

/// <summary>Stores preferences only. Credentials and session data must never go in this file.</summary>
public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The settings as they are now. Setting them also saves them.</summary>
    public AppSettings Current
    {
        get => field ??= Load();
        set
        {
            field = value;
            Save(value);
        }
    }

    public AppSettings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            if (File.Exists(path))
            {
                Trace.TraceWarning($"Settings could not be read, using defaults: {ex.Message}");
            }

            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(settings, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceError($"Settings could not be saved: {ex.Message}");
        }
    }
}
