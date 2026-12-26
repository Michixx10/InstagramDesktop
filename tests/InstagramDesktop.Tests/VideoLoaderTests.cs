using System.Net;
using System.Net.Http.Headers;
using InstagramDesktop.Infrastructure.Media;

namespace InstagramDesktop.Tests;

public class VideoLoaderTests
{
    private static readonly Uri First = new("https://cdn.test/1");
    private static readonly Uri Second = new("https://cdn.test/2");

    [Fact]
    public async Task ReadsAVideoWhileItLoads()
    {
        var server = new Server(1_000_000);
        var video = new VideoLoader(server).Show(First);
        server.Send(First, 300_000);

        Assert.True(await video.WaitForAsync(200_000).WaitAsync(Soon));
        using var reader = video.Open();
        Assert.Equal(1_000_000, reader.Length);
        var start = new byte[100_000];
        await reader.ReadExactlyAsync(start);
        Assert.Equal(Server.Bytes(0, 100_000), start);

        // The end is not here yet, so reading it waits.
        reader.Seek(-10, SeekOrigin.End);
        var end = new byte[10];
        var reading = reader.ReadExactlyAsync(end).AsTask();
        await Task.Delay(100);
        Assert.False(reading.IsCompleted);
        server.Send(First, 700_000);
        await reading.WaitAsync(Soon);
        Assert.Equal(Server.Bytes(999_990, 10), end);
        Assert.Equal(0, await reader.ReadAsync(end));
    }

    [Fact]
    public async Task GoesOnWhereTheConnectionBroke()
    {
        var server = new Server(1_000_000);
        var video = new VideoLoader(server).Show(First);
        server.Send(First, 400_000);
        await video.WaitForAsync(390_000).WaitAsync(Soon);
        server.Break(First);
        server.Send(First, 1_000_000);

        Assert.True(await video.WaitForAsync(1_000_000).WaitAsync(Soon));
        Assert.Equal(2, server.Requests.Count);
        Assert.InRange(server.Requests[1].From, 390_000, 400_000);
        using var copy = new MemoryStream();
        await video.Open().CopyToAsync(copy);
        Assert.Equal(Server.Bytes(0, 1_000_000), copy.ToArray());
    }

    [Fact]
    public async Task TheNextVideoGetsItsStartAndThenWaitsForTheOneOnScreen()
    {
        var server = new Server(5_000_000);
        var loader = new VideoLoader(server);
        var shown = loader.Show(First);
        server.Send(First, 1_000_000);
        var next = loader.Prepare(Second);
        server.Send(Second, 5_000_000);
        await Task.Delay(200);
        Assert.Equal(0, next.Loaded);
        server.Send(First, 400_000);

        Assert.True(await next.WaitForAsync(1_300_000).WaitAsync(Soon));
        await Task.Delay(100);
        Assert.InRange(next.Loaded, 1_300_000, 1_500_000);
        server.Send(First, 3_600_000);
        Assert.True(await shown.WaitForAsync(5_000_000).WaitAsync(Soon));
        server.Send(Second, 5_000_000);
        Assert.True(await next.WaitForAsync(5_000_000).WaitAsync(Soon));
    }

    [Fact]
    public async Task TheVideoOnScreenGivesWayUntilTheNextOneCanStart()
    {
        var server = new Server(5_000_000);
        var loader = new VideoLoader(server);
        var shown = loader.Show(First);
        server.Send(First, 1_400_000);
        await shown.WaitForAsync(1_300_000).WaitAsync(Soon);
        var next = loader.Prepare(Second);
        server.Send(Second, 100_000);
        server.Send(First, 3_600_000);
        await Task.Delay(300);
        Assert.InRange(shown.Loaded, 1_300_000, 1_500_000);

        // The player catches up, so the one on screen comes first again.
        await shown.Open().ReadExactlyAsync(new byte[1_100_000]);
        Assert.True(await shown.WaitForAsync(1_600_000).WaitAsync(Soon));
        server.Send(Second, 1_400_000);
        Assert.True(await next.WaitForAsync(1_300_000).WaitAsync(Soon));
        Assert.True(await shown.WaitForAsync(5_000_000).WaitAsync(Soon));
    }

    [Fact]
    public async Task StopsLoadingWhatWasScrolledPast()
    {
        var server = new Server(5_000_000);
        var loader = new VideoLoader(server);
        var passed = loader.Show(First);
        server.Send(First, 1_000_000);
        await passed.WaitForAsync(900_000).WaitAsync(Soon);
        loader.Show(Second);
        server.Send(First, 4_000_000);
        await Task.Delay(200);
        Assert.InRange(passed.Loaded, 900_000, 1_200_000);

        // Back at it, it is the same one and goes on.
        Assert.Same(passed, loader.Show(First));
        server.Send(First, 5_000_000);
        Assert.True(await passed.WaitForAsync(5_000_000).WaitAsync(Soon));
    }

    [Fact]
    public async Task SaysWhenAVideoCannotBeLoaded()
    {
        var gone = new VideoLoader(new Server(1_000_000) { Status = HttpStatusCode.Forbidden }).Show(First);
        Assert.False(await gone.WaitForAsync(1).WaitAsync(Soon));

        var tooLong = new VideoLoader(new Server(100_000_000)).Show(First);
        Assert.False(await tooLong.WaitForAsync(1).WaitAsync(Soon));
    }

    private static TimeSpan Soon => TimeSpan.FromSeconds(10);

    /// <summary>Sends only as much as a test allows.</summary>
    private sealed class Server(int size) : HttpMessageHandler
    {
        private readonly Dictionary<Uri, Pipe> _pipes = [];

        public HttpStatusCode Status { get; init; } = HttpStatusCode.PartialContent;

        public List<(Uri Address, long From)> Requests { get; } = [];

        public static byte[] Bytes(int from, int count) => [.. Enumerable.Range(from, count).Select(i => (byte)(i * 31 % 251))];

        public void Send(Uri address, int count) => PipeOf(address).Allow(count);

        public void Break(Uri address) => PipeOf(address).Break();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var from = request.Headers.Range!.Ranges.Single().From!.Value;
            lock (Requests)
            {
                Requests.Add((request.RequestUri!, from));
            }

            var content = new StreamContent(PipeOf(request.RequestUri!).Open((int)from, size));
            content.Headers.ContentRange = new ContentRangeHeaderValue(from, size - 1, size);
            return Task.FromResult(new HttpResponseMessage(Status) { Content = content });
        }

        private Pipe PipeOf(Uri address)
        {
            lock (_pipes)
            {
                return _pipes.TryGetValue(address, out var pipe) ? pipe : _pipes[address] = new();
            }
        }
    }

    private sealed class Pipe
    {
        private readonly SemaphoreSlim _news = new(0);
        private int _allowed;
        private bool _isBroken;

        public void Allow(int count)
        {
            Interlocked.Add(ref _allowed, count);
            _news.Release();
        }

        public void Break()
        {
            _isBroken = true;
            _news.Release();
        }

        public Stream Open(int from, int size) => new Body(this, from, size);

        private sealed class Body(Pipe pipe, int position, int size) : MemoryStream
        {
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                while (position < size)
                {
                    if (pipe._isBroken)
                    {
                        pipe._isBroken = false;
                        throw new IOException();
                    }

                    if (pipe._allowed > 0)
                    {
                        var count = Math.Min(Math.Min(buffer.Length, pipe._allowed), Math.Min(16_384, size - position));
                        Interlocked.Add(ref pipe._allowed, -count);
                        Bytes(position, count).CopyTo(buffer);
                        position += count;
                        return count;
                    }

                    await pipe._news.WaitAsync(cancellationToken);
                }

                return 0;
            }

            private static byte[] Bytes(int from, int count) => Server.Bytes(from, count);
        }
    }
}
