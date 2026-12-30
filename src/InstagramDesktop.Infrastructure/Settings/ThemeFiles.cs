using System.Text.Json;
using InstagramDesktop.Core.Configuration;

namespace InstagramDesktop.Infrastructure.Settings;

/// <summary>The themes that the user made or got from someone, one file each.</summary>
public sealed class ThemeFiles(string folder)
{
    // A theme has about 1 KB.
    private const long Largest = 100_000;

    public string Folder => folder;

    /// <summary>Every theme by its name, and one sentence about each file that is none.</summary>
    public (IReadOnlyList<OwnTheme> Themes, IReadOnlyList<string> Problems) ReadAll()
    {
        List<OwnTheme> themes = [];
        List<string> problems = [];
        foreach (var path in Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : [])
        {
            try
            {
                themes.Add(ReadFile(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                problems.Add($"{Path.GetFileName(path)} could not be read. {ex.Message}");
            }
        }

        return ([.. themes.OrderBy(theme => theme.Name, StringComparer.CurrentCultureIgnoreCase)], problems);
    }

    /// <summary>Null if it is gone or broken.</summary>
    public OwnTheme? Read(string file)
    {
        try
        {
            // The name comes from the settings file, and must not lead out of the folder.
            return file.Length == 0 || Path.GetFileName(file) != file ? null : ReadFile(Path.Combine(folder, file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Gives the theme back with the name of its file, which is new if it had none.</summary>
    /// <exception cref="IOException">Windows did not let the app write it.</exception>
    /// <exception cref="UnauthorizedAccessException">The same.</exception>
    public OwnTheme Save(OwnTheme theme)
    {
        Directory.CreateDirectory(folder);
        var saved = theme.File.Length > 0 ? theme : theme with { File = NewFile(theme.Name) };
        File.WriteAllText(Path.Combine(folder, saved.File), saved.ToJson());
        return saved;
    }

    /// <exception cref="IOException">Windows did not let the app delete it.</exception>
    /// <exception cref="UnauthorizedAccessException">The same.</exception>
    public void Delete(OwnTheme theme) => File.Delete(Path.Combine(folder, theme.File));

    private static OwnTheme ReadFile(string path) => new FileInfo(path).Length > Largest
        ? throw new JsonException("It is too large for a theme.")
        : OwnTheme.Parse(File.ReadAllText(path)) with { File = Path.GetFileName(path) };

    private string NewFile(string name)
    {
        var plain = string.Join('-', string.Concat(name.ToLowerInvariant().Select(letter => char.IsLetterOrDigit(letter) ? letter : ' ')).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        plain = plain.Length == 0 ? "theme" : plain;
        var file = $"{plain}.json";
        for (var number = 2; File.Exists(Path.Combine(folder, file)); number++)
        {
            file = $"{plain}-{number}.json";
        }

        return file;
    }
}
