using InstagramDesktop.App.Views;
using Microsoft.Windows.Storage.Pickers;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace InstagramDesktop.App.Services;

/// <summary>Files the user chooses, and pictures the app writes for an upload.</summary>
internal static class FilePicker
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "InstagramDesktop");

    /// <summary>A place for a file that only has to last until it is sent.</summary>
    public static string NewFile(string extension)
    {
        Directory.CreateDirectory(Folder);
        return Path.Combine(Folder, Guid.NewGuid().ToString("N") + extension);
    }

    /// <summary>Deletes what was written for messages and posts before.</summary>
    public static void DeleteFiles()
    {
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // There was nothing, or one is still in use. The next start tries again.
        }
    }

    /// <returns>The paths of the chosen files. None if the user cancelled.</returns>
    public static async Task<IReadOnlyList<string>> PickAsync(bool allowsMany, IReadOnlyList<string> types)
    {
        var picker = new FileOpenPicker(Show.Window.AppWindow.Id) { SuggestedStartLocation = PickerLocationId.PicturesLibrary, ViewMode = PickerViewMode.Thumbnail };
        foreach (var type in types)
        {
            picker.FileTypeFilter.Add(type);
        }

        return allowsMany
            ? [.. (await picker.PickMultipleFilesAsync()).Select(file => file.Path)]
            : await picker.PickSingleFileAsync() is { } one ? [one.Path] : [];
    }

    public static async Task SaveAsPngAsync(IRandomAccessStream picture, string file)
    {
        var decoder = await BitmapDecoder.CreateAsync(picture);
        using var pixels = await decoder.GetSoftwareBitmapAsync();
        await File.WriteAllBytesAsync(file, []);
        using var target = await (await StorageFile.GetFileFromPathAsync(file)).OpenAsync(FileAccessMode.ReadWrite);
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, target);
        encoder.SetSoftwareBitmap(pixels);
        await encoder.FlushAsync();
    }
}
