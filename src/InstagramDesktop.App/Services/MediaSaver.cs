using System.Diagnostics;
using System.Net.Http;
using InstagramDesktop.Core.Models;
using Windows.Storage;

namespace InstagramDesktop.App.Services;

/// <summary>
/// Saves photos and videos in the user's Downloads folder. It is not Pictures, because Windows' ransomware protection
/// (controlled folder access) refuses that to apps it does not know, and turning that off is not for this app to ask.
/// </summary>
public sealed class MediaSaver(PostActions actions)
{
    private const string Name = "Instagram";

    // Only Instagram's own media servers and GIPHY's were checked, so it follows them nowhere else. They need no login, and get none.
    private static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromMinutes(5) };

    /// <summary>Saving the same thing again replaces the file.</summary>
    /// <param name="files">What to save, and its name without an ending.</param>
    public async Task SaveAsync(IReadOnlyList<(string Name, PostMedia Media)> files)
    {
        try
        {
            actions.Report("Saving…");
            var folder = Directory.CreateDirectory(Path.Combine(UserDataPaths.GetDefault().Downloads, Name)).FullName;
            foreach (var (name, media) in files)
            {
                await DownloadAsync(media.Largest, Path.Combine(folder, string.Concat(name.Split(Path.GetInvalidFileNameChars()))));
            }

            actions.Report($"Saved in Downloads\\{Name}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            Trace.TraceWarning($"Something could not be saved: {(ex as HttpRequestException)?.StatusCode.ToString() ?? ex.GetType().Name}");
            actions.Report("This could not be downloaded. Refresh and try again.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Something could not be saved: {ex.GetType().Name}");
            actions.Report("This could not be written to your Downloads folder.");
        }
    }

    /// <summary>Reads a small file, such as a sticker, into memory.</summary>
    public static Task<byte[]> ReadAsync(Uri address, CancellationToken stop) => Http.GetByteArrayAsync(address, stop);

    /// <returns>The path of the file, with the ending that fits.</returns>
    public static async Task<string> DownloadAsync(Uri address, string pathWithoutEnding)
    {
        using var answer = await Http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead);
        answer.EnsureSuccessStatusCode();
        var path = pathWithoutEnding + answer.Content.Headers.ContentType?.MediaType switch
        {
            "video/mp4" => ".mp4",
            "image/webp" => ".webp",
            "image/png" => ".png",
            "image/heic" => ".heic",
            _ => ".jpg",
        };

        // Half a file never gets the real name.
        var part = path + ".part";
        try
        {
            await using (var file = File.Create(part))
            {
                await answer.Content.CopyToAsync(file);
            }

            File.Move(part, path, overwrite: true);
        }
        catch
        {
            File.Delete(part);
            throw;
        }

        return path;
    }
}
