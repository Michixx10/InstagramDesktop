using InstagramDesktop.Core.Creation;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Settings;

namespace InstagramDesktop.Tests;

public sealed class DraftStoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;

    private string Details => Path.Combine(_root, "drafts.bin");

    private string Folder => Path.Combine(_root, "drafts");

    [Fact]
    public async Task KeepsEverythingAndItsOwnCopies()
    {
        var photo = NewFile("photo.jpg", "photo");
        var draft = new SavedDraft
        {
            Id = "1",
            At = DateTimeOffset.UnixEpoch,
            IsStory = true,
            Ratio = 16.0 / 9,
            Caption = "Two\nlines",
            Place = new("5", "6", "A place", "A street 1", 1.5, -2.5),
            Collaborators = [new("7", "friend", "A friend", new Uri("https://example.com/a.jpg"), true)],
            HidesLikes = true,
            DisablesComments = true,
            IsAi = true,
            Items =
            [
                new()
                {
                    File = photo,
                    Zoom = 1.35,
                    CenterX = 0.1,
                    CenterY = 0.9,
                    Look = PictureLook.Presets[4].Look,
                    Description = "A tree",
                    Tags = [new(new("8", "other", "", null, false), 0.25, 0.75)],
                    Background = 0xFFED4956,
                    StoryScale = 2.5,
                    StoryX = -10.25,
                    StoryY = 20,
                    Texts = [new("Words", 0xFF4A5DF9, 84, true, 540, 960)],
                    Strokes = [new(0xFF0C1014, 18, [new(1.5, 2), new(3, 4)])],
                },
                new() { File = NewFile("video.mp4", "video"), IsVideo = true, Start = 1.1, End = 7.3, Cover = 2.2, IsMuted = true },
            ],
        };
        Assert.True(await new DraftStore(Details, Folder).SaveAsync(draft));
        File.Delete(photo);

        var store = new DraftStore(Details, Folder);
        var kept = Assert.Single(store.Load());
        Assert.Equal(["photo", "video"], kept.Items.Select(item => File.ReadAllText(store.PathOf(item))));
        Assert.Equal([".jpg", ".mp4"], kept.Items.Select(item => Path.GetExtension(item.File)));
        Assert.Equivalent(draft with { Items = [.. draft.Items.Zip(kept.Items, (item, copy) => item with { File = copy.File })] }, kept, strict: true);

        // The page finds a look and a shape by comparing them.
        Assert.Equal(PictureLook.Presets[4].Look, kept.Items[0].Look);
        Assert.Equal(16.0 / 9, kept.Ratio);
    }

    [Fact]
    public async Task SavingAgainReplacesTheDraft()
    {
        var store = new DraftStore(Details, Folder);
        await store.SaveAsync(Draft("1", "a.jpg", "b.jpg"));
        await store.SaveAsync(Draft("2", "c.jpg"));
        var opened = store.Load()[1];
        var stays = opened.Items[1] with { File = store.PathOf(opened.Items[1]) };

        Assert.True(await store.SaveAsync(opened with { Caption = "New", Items = [stays, new() { File = NewFile("d.jpg", "d.jpg") }] }));
        Assert.Equal(["1", "2"], store.Load().Select(draft => draft.Id));
        Assert.Equal("New", store.Load()[0].Caption);
        Assert.Equal(opened.Items[1].File, store.Load()[0].Items[0].File);
        Assert.Equal(["b.jpg", "c.jpg", "d.jpg"], Copies());
    }

    [Fact]
    public async Task DeletingLeavesNoCopies()
    {
        var store = new DraftStore(Details, Folder);
        await store.SaveAsync(Draft("1", "a.jpg", "b.jpg"));
        await store.SaveAsync(Draft("2", "c.jpg"));
        store.Remove("1", store.PathOf(store.Load()[1].Items[0]));
        Assert.Equal(["b.jpg", "c.jpg"], Copies());

        store.Remove("1", store.PathOf(store.Load()[1].Items[0]));
        Assert.Equal("2", Assert.Single(store.Load()).Id);

        Assert.True(store.Delete("2"));
        Assert.Empty(store.Load());
        Assert.Empty(Copies());
    }

    [Fact]
    public async Task ADraftThatCannotBeCopiedChangesNothing()
    {
        var store = new DraftStore(Details, Folder);
        await store.SaveAsync(Draft("1", "a.jpg"));
        var opened = store.Load()[0];
        Assert.False(await store.SaveAsync(opened with { Items = [new() { File = NewFile("b.jpg", "b.jpg") }, new() { File = Path.Combine(_root, "gone.jpg") }] }));
        Assert.Equal(opened.Items[0].File, store.Load()[0].Items[0].File);
        Assert.Equal(["a.jpg"], Copies());
    }

    [Fact]
    public async Task ADraftWhoseDetailsCannotBeWrittenChangesNothing()
    {
        var store = new DraftStore(Details, Folder);
        await store.SaveAsync(Draft("1", "a.jpg"));
        using (File.Open(Details, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.False(await store.SaveAsync(Draft("2", "b.jpg")));
        }

        Assert.Equal("1", Assert.Single(store.Load()).Id);
        Assert.Equal(["a.jpg"], Copies());
    }

    [Fact]
    public async Task ReadOnlyFilesCanBeDeletedAgain()
    {
        var store = new DraftStore(Details, Folder);
        var draft = Draft("1", "a.jpg");
        File.SetAttributes(draft.Items[0].File, FileAttributes.ReadOnly);
        await store.SaveAsync(draft);
        File.SetAttributes(draft.Items[0].File, FileAttributes.Normal);
        store.Delete("1");
        Assert.Empty(Copies());
    }

    [Fact]
    public async Task NothingIsKeptAfterLoggingOut()
    {
        var store = new DraftStore(Details, Folder);
        await store.SaveAsync(Draft("1", "a.jpg"));

        // Enough files that it is still copying when the user logs out.
        var saving = store.SaveAsync(Draft("2", [.. Enumerable.Range(0, 50).Select(i => $"{i}.jpg")]));
        store.Clear();
        Assert.False(await saving);
        Assert.Empty(store.Load());
        Assert.Empty(Copies());
    }

    [Fact]
    public async Task CleansUpOnlyWhatNoDraftHas()
    {
        var store = new DraftStore(Details, Folder);
        await store.SaveAsync(Draft("1", "a.jpg"));
        File.WriteAllText(Path.Combine(Folder, "stray.mp4"), "stray");
        store.CleanUp();
        Assert.Equal(["a.jpg"], Copies());

        // The copies may be all that is left, so they are not touched while the details can't be read.
        File.WriteAllText(Details, "damaged");
        store.CleanUp();
        Assert.Empty(store.Load());
        Assert.Equal(["a.jpg"], Copies());
        Assert.True(await store.SaveAsync(Draft("2", "b.jpg")));
        Assert.Equal("2", Assert.Single(store.Load()).Id);
    }

    [Fact]
    public void ReadsWhatAnOlderVersionWrote()
    {
        new PrivateStore<object[]>(Details).Save([new { Id = "1", Items = new[] { new { File = "a.jpg" } } }]);
        var draft = Assert.Single(new DraftStore(Details, Folder).Load());
        Assert.Equal((1, 1, PictureLook.None, 0), (draft.Items[0].Zoom, draft.Items[0].StoryScale, draft.Items[0].Look, draft.Items[0].Texts.Count));
        Assert.Empty(draft.Collaborators);
    }

    [Fact]
    public void StartsWithoutAnyDrafts()
    {
        var store = new DraftStore(Details, Folder);
        store.CleanUp();
        store.Clear();
        Assert.Empty(store.Load());
        Assert.True(store.Delete("1"));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private SavedDraft Draft(string id, params string[] files) => new() { Id = id, Items = [.. files.Select(file => new SavedItem { File = NewFile(file, file) })] };

    private string NewFile(string name, string content)
    {
        var file = Path.Combine(_root, name);
        File.WriteAllText(file, content);
        return file;
    }

    /// <summary>What is in the copies, which are named at random.</summary>
    private string[] Copies() => [.. Directory.GetFiles(Folder).Select(File.ReadAllText).Order()];
}
