using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using InstagramDesktop.Infrastructure.Updates;

namespace InstagramDesktop.Tests;

public sealed class ReleasesTests : IDisposable
{
    private const string Own = "https://github.com/Michixx10/InstagramDesktop/releases/download/v1.7.0/InstagramDesktop-Setup.exe";
    private static readonly Version Current = new(1, 6, 0, 0);
    private static readonly byte[] Setup = [.. Enumerable.Range(0, 600_000).Select(number => (byte)number)];

    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void ReadsANewerVersion()
    {
        var update = Releases.Read(Release("v1.7.0", Own, "### Added\r\n\r\n- **An updater.** It asks [GitHub](docs/a.md)\r\n"), Current);

        Assert.Equal(new AppUpdate(new Version(1, 7, 0), "Added\n\n• An updater. It asks GitHub", new Uri(Own), Setup.Length, Convert.ToHexStringLower(SHA256.HashData(Setup))), update);
    }

    [Theory]
    [InlineData("v1.6.0", Own)] // the same
    [InlineData("v1.5.9", Own)] // older
    [InlineData("beta", Own)]
    [InlineData("v1.7.0", "https://github.com/someone/else/releases/download/v1.7.0/InstagramDesktop-Setup.exe")]
    [InlineData("v1.7.0", "http://github.com/Michixx10/InstagramDesktop/releases/download/v1.7.0/InstagramDesktop-Setup.exe")]
    public void IgnoresOtherReleases(string tag, string address) => Assert.Null(Releases.Read(Release(tag, address), Current));

    [Fact]
    public void IgnoresAReleaseWithoutAChecksum() => Assert.Null(Releases.Read(Release("v1.7.0", Own).Replace("sha256:", "md5:"), Current));

    [Fact]
    public async Task NoReleaseIsNoUpdate() => Assert.Null(await Create(HttpStatusCode.NotFound, []).FindAsync(Current));

    [Fact]
    public async Task KeepsOnlyTheFileThatWasReleased()
    {
        var update = Releases.Read(Release("v1.7.0", Own), Current)!;
        var last = 0d;

        var path = await Create(HttpStatusCode.OK, Setup).DownloadAsync(update, new Progress(value => last = value));
        Assert.Equal(Setup, await File.ReadAllBytesAsync(path));
        Assert.Equal(1, last);

        // Something else, a part of it, and more than it.
        foreach (var wrong in new byte[][] { [.. Setup.Reverse()], Setup[..1000], [.. Setup, 1] })
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => Create(HttpStatusCode.OK, wrong).DownloadAsync(update, new Progress(_ => { })));
            Assert.Empty(Directory.GetFiles(_folder));
        }

        Create(HttpStatusCode.OK, []).DeleteFiles();
        Assert.False(Directory.Exists(_folder));
    }

    private static string Release(string tag, string address, string body = "") => JsonSerializer.Serialize(new
    {
        tag_name = tag,
        body,
        assets = new object[]
        {
            new { name = "Source.zip" },
            new { name = "InstagramDesktop-Setup.exe", browser_download_url = address, size = Setup.Length, digest = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Setup)) },
        },
    });

    private Releases Create(HttpStatusCode status, byte[] content) => new(new Answer(status, content), _folder);

    private sealed class Answer(HttpStatusCode status, byte[] content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(content) });
    }

    // The one of .NET reports later, on another thread.
    private sealed class Progress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
