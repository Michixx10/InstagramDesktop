using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using InstagramDesktop.Core.Models;
using InstagramDesktop.Infrastructure.Settings;

namespace InstagramDesktop.Tests;

public sealed class PrivateStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    private string FilePath => Path.Combine(_folder, "last-visit.bin");

    [Fact]
    public void KeepsTheLastVisitWithoutPlainText()
    {
        var post = new FeedPost("1", "abc", "friend", new Uri("https://example.com/a.jpg"), true, "", "A caption", DateTimeOffset.UnixEpoch, 12, 3,
            [new PostMedia(new Uri("https://example.com/b.jpg"), new Uri("https://example.com/b.mp4"), 1.25, "")], IsLiked: true) { AuthorId = "9", Sound = "Song", IsFollowingAuthor = false };
        var thread = new ChatThread("5", "6", "7", "8", "A friend", [], [new Person("9", "friend", "", null, false)], false, false, true, "secret words", DateTimeOffset.UnixEpoch, null, []) { CallId = "4" };
        var store = new PrivateStore<LastVisit>(FilePath);
        store.Save(new LastVisit(DateTimeOffset.UnixEpoch, "me", null, [post], [new StoryAuthor("friend", null, true) { Id = "9" }], [thread]) { Seen = new Dictionary<string, long> { ["1_9"] = 300 } });

        var visit = store.Load()!;
        Assert.Equal(("abc", "Song", true, false, 12), (visit.Posts[0].Code, visit.Posts[0].Sound, visit.Posts[0].IsLiked, visit.Posts[0].IsFollowingAuthor, visit.Posts[0].Likes));
        Assert.Equal(post.Media, visit.Posts[0].Media);
        Assert.Equal(("9", true), (visit.Stories[0].Id, visit.Stories[0].HasUnseen));
        Assert.Equal(("secret words", "4", true, "friend"), (visit.Threads[0].Preview, visit.Threads[0].CallId, visit.Threads[0].IsUnread, visit.Threads[0].People[0].Username));
        Assert.Equal(300, visit.Seen["1_9"]);
        Assert.DoesNotContain("secret", Encoding.UTF8.GetString(File.ReadAllBytes(FilePath)));

        store.Delete();
        Assert.Null(store.Load());
    }

    // A version before this one did not know where the song of a post leads.
    [Fact]
    public void ReadsAnOlderVisit()
    {
        var post = new FeedPost("1", "abc", "friend", null, false, "", "", DateTimeOffset.UnixEpoch, 0, 0, [])
        {
            Sound = "Song", SongId = "700", Song = new PostSong("Song", new Uri("https://example.com/a.mp4"), 1, 2) { Id = "700" },
        };
        var older = JsonSerializer.SerializeToNode(new LastVisit(DateTimeOffset.UnixEpoch, "me", null, [post], [], []))!.AsObject();
        Assert.True(older.Remove("Seen") && older["Posts"]![0]!.AsObject().Remove("SongId") && older["Posts"]![0]!["Song"]!.AsObject().Remove("Id"));
        new PrivateStore<JsonObject>(FilePath).Save(older);

        var visit = new PrivateStore<LastVisit>(FilePath).Load()!;
        Assert.Empty(visit.Seen);
        var read = visit.Posts[0];
        Assert.Equal(("Song", "", "Song", ""), (read.Sound, read.SongId, read.Song!.Name, read.Song.Id));
    }

    [Fact]
    public void KeepsPinnedPeopleInTheirOrder()
    {
        Recipient[] pins = [new("9", "", "A friend", "friend", new Uri("https://example.com/a.jpg")), new("", "5", "A group", "3 people", null)];
        new PrivateStore<Recipient[]>(FilePath).Save(pins);
        Assert.Equal(pins, new PrivateStore<Recipient[]>(FilePath).Load());
    }

    [Fact]
    public void IgnoresAFileItCannotRead()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "not encrypted");
        Assert.Null(new PrivateStore<LastVisit>(FilePath).Load());
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}
