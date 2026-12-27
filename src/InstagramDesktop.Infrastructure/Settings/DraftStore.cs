using System.Diagnostics;
using InstagramDesktop.Core.Creation;

namespace InstagramDesktop.Infrastructure.Settings;

/// <summary>Keeps the drafts that were put aside, with a copy of each of their files, so they still work when the user moves or deletes the original. Use this class on one thread only.</summary>
/// <param name="path">The encrypted file with the details.</param>
/// <param name="folder">Where the copies are. Nothing else may be in there.</param>
public sealed class DraftStore(string path, string folder)
{
    private readonly PrivateStore<SavedDraft[]> _details = new(path);
    private int _clears;

    /// <summary>Newest first.</summary>
    public IReadOnlyList<SavedDraft> Load() => _details.Load() ?? [];

    public string PathOf(SavedItem item) => Path.Combine(folder, item.File);

    /// <summary>Copies the files that are not here yet, and keeps the draft in place of an older one with the same id.</summary>
    /// <returns>Whether all of it is kept. If not, nothing has changed.</returns>
    public async Task<bool> SaveAsync(SavedDraft draft)
    {
        var clears = _clears;
        List<string> copies = [];
        try
        {
            // A long video takes a while.
            var items = await Task.Run(() =>
            {
                Directory.CreateDirectory(folder);
                return draft.Items.Select(item => item with { File = Copy(item.File, copies) }).ToArray();
            });
            var all = Load();

            // Whoever logged out meanwhile wants nothing kept.
            if (clears == _clears && Write(all, [draft with { Items = items }, .. all.Where(other => other.Id != draft.Id)]))
            {
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"A draft could not be copied: {ex.GetType().Name}");
        }

        _ = DeleteFilesAsync(copies);
        return false;
    }

    /// <summary>Deletes a draft with its copies.</summary>
    /// <returns>Whether it is gone.</returns>
    public bool Delete(string id)
    {
        var all = Load();
        return Write(all, [.. all.Where(draft => draft.Id != id)]);
    }

    /// <summary>Takes one photo or video out of a draft. A draft without any is deleted.</summary>
    /// <param name="file">The path of the copy.</param>
    public void Remove(string id, string file)
    {
        var all = Load();
        Write(all, [.. all
            .Select(draft => draft.Id == id ? draft with { Items = [.. draft.Items.Where(item => PathOf(item) != file)] } : draft)
            .Where(draft => draft.Items.Count > 0)]);
    }

    public void Clear()
    {
        _clears++;
        _details.Delete();
        _ = DeleteFilesAsync(Copies());
    }

    /// <summary>Deletes copies that no draft has, for example because the app was closed while it copied. Only for the start, as long as nothing is copied.</summary>
    public void CleanUp()
    {
        // Nobody knows whose copies they are while the details can't be read.
        var all = _details.Load();
        if (all is not null || !File.Exists(path))
        {
            _ = DeleteFilesAsync(Copies().Except(Files(all ?? [])));
        }
    }

    private bool Write(IReadOnlyList<SavedDraft> before, SavedDraft[] after)
    {
        if (!_details.Save(after))
        {
            return false;
        }

        _ = DeleteFilesAsync(Files(before).Except(Files(after)));
        return true;
    }

    private IEnumerable<string> Files(IEnumerable<SavedDraft> drafts) => drafts.SelectMany(draft => draft.Items).Select(PathOf);

    private string[] Copies()
    {
        try
        {
            return Directory.GetFiles(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // No draft was ever saved.
            return [];
        }
    }

    private string Copy(string file, List<string> copies)
    {
        // The files of a draft that was opened from here.
        if (Path.GetDirectoryName(file) == folder)
        {
            return Path.GetFileName(file);
        }

        var name = Guid.NewGuid().ToString("N") + Path.GetExtension(file);
        var copy = Path.Combine(folder, name);
        copies.Add(copy);
        File.Copy(file, copy);

        // Windows would not delete a copy that is read-only like its original.
        File.SetAttributes(copy, FileAttributes.Normal);
        return name;
    }

    /// <summary>A player can hold on to a file for a while after it was closed, so that one is tried again for about a minute, and then at the next start.</summary>
    private static async Task DeleteFilesAsync(IEnumerable<string> files)
    {
        string[] left = [.. files];
        for (var pause = 1; ; pause *= 2)
        {
            left = [.. left.Where(file => !TryDelete(file))];
            if (left.Length == 0 || pause > 32)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(pause));
        }

        if (left.Length > 0)
        {
            Trace.TraceWarning($"{left.Length} files of drafts could not be deleted yet.");
        }
    }

    private static bool TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
