using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace InstagramDesktop.Infrastructure.Updates;

/// <param name="Changes">What is new, as plain text.</param>
/// <param name="Sha256">GitHub's checksum of the setup file.</param>
public sealed record AppUpdate(Version Version, string Changes, Uri Setup, long Size, string Sha256);

/// <summary>Finds newer versions among the releases of this project on GitHub, and downloads their setup file.</summary>
/// <param name="folder">Holds the setup file for as long as it is needed. Nothing else may be in it.</param>
public sealed partial class Releases(HttpMessageHandler handler, string folder)
{
    private const string Project = "Michixx10/InstagramDesktop";
    private const string SetupName = "InstagramDesktop-Setup.exe";
    private const string Checksum = "sha256:";
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http = new(handler) { Timeout = LongestWait, DefaultRequestHeaders = { { "User-Agent", "InstagramDesktop" } } };

    /// <returns>The newest version, or null if that is this one.</returns>
    /// <exception cref="HttpRequestException">GitHub did not answer as expected.</exception>
    /// <exception cref="OperationCanceledException">GitHub took too long.</exception>
    /// <exception cref="JsonException">The answer was something else.</exception>
    public async Task<AppUpdate?> FindAsync(Version current)
    {
        using var answer = await _http.GetAsync($"https://api.github.com/repos/{Project}/releases/latest");
        if (answer.StatusCode == HttpStatusCode.NotFound)
        {
            // Nothing was released yet.
            return null;
        }

        answer.EnsureSuccessStatusCode();
        return Read(await answer.Content.ReadAsStringAsync(), current);
    }

    /// <returns>The path of the setup file, once it is complete and has the right checksum.</returns>
    /// <exception cref="InvalidDataException">It is not the file that was released.</exception>
    public async Task<string> DownloadAsync(AppUpdate update, IProgress<double> progress)
    {
        using var stop = new CancellationTokenSource(LongestWait);
        using var answer = await _http.GetAsync(update.Setup, HttpCompletionOption.ResponseHeadersRead, stop.Token);
        answer.EnsureSuccessStatusCode();
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"InstagramDesktop-{update.Version}.exe");
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var from = await answer.Content.ReadAsStreamAsync(stop.Token))
            await using (var to = File.Create(path))
            {
                var part = new byte[256 * 1024];
                long done = 0;
                while (true)
                {
                    // The time limit is for each part, because the whole file can take long.
                    stop.CancelAfter(LongestWait);
                    var count = await from.ReadAsync(part, stop.Token);
                    done += count;
                    if (count == 0 || done > update.Size)
                    {
                        break;
                    }

                    hash.AppendData(part, 0, count);
                    await to.WriteAsync(part.AsMemory(0, count), stop.Token);
                    progress.Report((double)done / update.Size);
                }
            }

            return Convert.ToHexString(hash.GetHashAndReset()).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase)
                ? path
                : throw new InvalidDataException("The setup file is not the one that was released.");
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }

    /// <summary>Removes the setup file of the last update.</summary>
    public void DeleteFiles()
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It is still running. The next start tries again.
        }
    }

    internal static AppUpdate? Read(string text, Version current)
    {
        using var document = JsonDocument.Parse(text);
        var release = document.RootElement;
        if (!Version.TryParse(Text(release, "tag_name").TrimStart('v'), out var version) || version <= new Version(current.ToString(3))
            || !release.TryGetProperty("assets", out var files) || files.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        // Only a file of this project's own releases, and only one whose content can be checked.
        var setup = files.EnumerateArray().FirstOrDefault(file => Text(file, "name") == SetupName);
        var address = Text(setup, "browser_download_url");
        var checksum = Text(setup, "digest");
        return address.StartsWith($"https://github.com/{Project}/releases/download/", StringComparison.Ordinal)
            && checksum.StartsWith(Checksum, StringComparison.Ordinal)
            && setup.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) && bytes > 0
            ? new AppUpdate(version, ToPlainText(Text(release, "body")), new Uri(address), bytes, checksum[Checksum.Length..])
            : null;
    }

    private static string Text(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static string ToPlainText(string markdown) =>
        Link().Replace(ListMark().Replace(HeadingMark().Replace(markdown.ReplaceLineEndings("\n").Replace("**", "", StringComparison.Ordinal), ""), "• "), "$1").Trim();

    [GeneratedRegex("^#+ ", RegexOptions.Multiline)]
    private static partial Regex HeadingMark();

    [GeneratedRegex("^[-*] ", RegexOptions.Multiline)]
    private static partial Regex ListMark();

    [GeneratedRegex(@"\[([^\]\n]+)\]\([^)\n]+\)")]
    private static partial Regex Link();
}
