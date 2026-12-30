using System.Security.Cryptography;
using System.Text.Json;
using InstagramDesktop.Core.Configuration;

namespace InstagramDesktop.Infrastructure.Settings;

/// <summary>The themes that the user made or got from someone, one file each.</summary>
public sealed class ThemeFiles(string folder)
{
    // A theme has about 1 KB.
    private const long Largest = 100_000;

    // The names of its own copies end with so many characters of what is in them.
    private const int PictureCode = 8;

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
                var theme = ReadFile(path);
                themes.Add(theme);
                problems.AddRange(PicturesOf(theme).Where(picture => PathOf(picture) is null).Select(picture => $"{theme.Name} needs the picture {picture}, which is not in the themes folder."));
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

    /// <summary>The path of a picture that a theme names. Null if it names none, or if the file is not there.</summary>
    public string? PathOf(string? picture) => picture is not null && Path.Combine(folder, picture) is var path && File.Exists(path) ? path : null;

    /// <summary>Puts a copy of a picture beside a saved theme, and gives back the name of the copy.</summary>
    /// <exception cref="IOException">Windows did not let the app write it.</exception>
    /// <exception cref="UnauthorizedAccessException">The same.</exception>
    public string AddPicture(OwnTheme theme, string path)
    {
        // Another picture gets another name, because the app keeps showing the one that it knows by a name.
        var name = $"{PictureStart(theme)}{Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)))[..PictureCode]}{Path.GetExtension(path)}";
        if (!File.Exists(Path.Combine(folder, name)))
        {
            File.Copy(path, Path.Combine(folder, name));
        }

        return name;
    }

    /// <summary>Deletes the copies that <see cref="AddPicture"/> made for a theme and that no theme uses any more. Other pictures stay.</summary>
    public void DeleteUnusedPictures(OwnTheme theme)
    {
        var (themes, problems) = ReadAll();
        if (problems.Count > 0)
        {
            // A file that cannot be read now may need them.
            return;
        }

        var used = themes.SelectMany(PicturesOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var start = PictureStart(theme);
        foreach (var path in Directory.Exists(folder) ? Directory.GetFiles(folder, $"{start}*") : [])
        {
            // Someone can have a picture of their own there whose name starts the same.
            var code = Path.GetFileNameWithoutExtension(path)[start.Length..];
            if (code.Length == PictureCode && code.All(char.IsAsciiHexDigitLower) && !used.Contains(Path.GetFileName(path)))
            {
                try
                {
                    File.Delete(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // It is still on screen. The next change of this theme tries again.
                }
            }
        }
    }

    // The other icons are codes, which have no ending.
    private static IEnumerable<string> PicturesOf(OwnTheme theme) => theme.TabIcons.Values.Append(theme.Wallpaper ?? "").Where(Path.HasExtension);

    private static string PictureStart(OwnTheme theme) => $"{Path.GetFileNameWithoutExtension(theme.File)}-picture-";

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
