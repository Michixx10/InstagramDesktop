using System.Diagnostics;
using System.Net.Http.Headers;

namespace InstagramDesktop.Infrastructure.Media;

/// <summary>
/// Loads the video on screen and the one that comes next. Windows' own player only fetches the first moment of a video
/// that waits, so the next reel would start, freeze and start again.
/// </summary>
public sealed class VideoLoader(HttpMessageHandler handler)
{
    /// <summary>
    /// With this much of it a video can start. Windows' player reads blocks of 256 KB, and once it plays it asks for four of
    /// them at once. With fewer, there is a moment of sound and then nothing until they are here.
    /// </summary>
    public const int EnoughToStart = 4 * 256 * 1024;

    // A video that waits gets what it needs to start and a bit more. That goes before the rest of the one on screen, once
    // this has enough beyond what the player asked for, which is about two seconds more than what it plays.
    private const int Lead = 5 * 256 * 1024;
    private const int EnoughAhead = 2 * 256 * 1024;
    private const int Step = 128 * 1024;

    // The one before, the one on screen, the next one, and one more for changing direction.
    private const int MostKept = 4;

    // shortcut: a longer video is left to Windows' player, which loads it bit by bit. Keep only a part of it here if those freeze.
    private const long LargestSize = 80_000_000;
    private const int MostFailures = 3;
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(15);

    private readonly HttpClient _http = new(handler);
    private readonly Lock _lock = new();
    private readonly List<LoadingVideo> _kept = [];
    private LoadingVideo? _onScreen;
    private LoadingVideo? _next;

    /// <summary>The video the user looks at. It comes first.</summary>
    public LoadingVideo Show(Uri address)
    {
        lock (_lock)
        {
            _onScreen = Keep(address);
            if (_next == _onScreen)
            {
                _next = null;
            }

            return Start(_onScreen);
        }
    }

    /// <summary>The video that probably comes after it.</summary>
    public LoadingVideo Prepare(Uri address)
    {
        lock (_lock)
        {
            return Start(_next = Keep(address));
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _kept.Clear();
            _onScreen = _next = null;
        }
    }

    private LoadingVideo Keep(Uri address)
    {
        var video = _kept.Find(v => v.Address == address) ?? new LoadingVideo(address);
        _kept.Remove(video);
        _kept.Add(video);
        if (_kept.Count > MostKept)
        {
            _kept.RemoveAt(0);
        }

        return video;
    }

    private LoadingVideo Start(LoadingVideo video)
    {
        if (!video.IsLoading && !video.IsWhole && IsWanted(video))
        {
            video.IsLoading = true;
            video.SetFailed(false);
            _ = Task.Run(() => LoadAsync(video));
        }

        return video;
    }

    private bool IsWanted(LoadingVideo video) =>
        video.IsNeeded || video == _onScreen || (video == _next && (_onScreen is not { IsLoading: true } || (video.Loaded < Lead && IsAhead(_onScreen))));

    private static bool IsAhead(LoadingVideo video) => video.Loaded >= Lead && video.Ahead >= EnoughAhead;

    private bool MustGiveWay(LoadingVideo video)
    {
        lock (_lock)
        {
            return video == _onScreen && IsAhead(video) && _next is { IsLoading: true, Loaded: < Lead };
        }
    }

    private async Task LoadAsync(LoadingVideo video)
    {
        var failures = 0;
        while (failures < MostFailures)
        {
            try
            {
                using var patience = new CancellationTokenSource(LongestWait);
                using var request = new HttpRequestMessage(HttpMethod.Get, video.Address);
                request.Headers.Range = new RangeHeaderValue(video.Loaded, null);
                using var answer = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, patience.Token).ConfigureAwait(false);
                answer.EnsureSuccessStatusCode();
                var headers = answer.Content.Headers;
                if ((headers.ContentRange?.Length ?? headers.ContentLength) is not (> 0 and <= LargestSize and var length)
                    || (headers.ContentRange?.From ?? 0) != video.Loaded)
                {
                    break;
                }

                await using var body = await answer.Content.ReadAsStreamAsync(patience.Token).ConfigureAwait(false);
                while (true)
                {
                    patience.CancelAfter(LongestWait);
                    var rest = video.Rest((int)length, Step);
                    var count = await body.ReadAtLeastAsync(rest, rest.Length, throwOnEndOfStream: false, patience.Token).ConfigureAwait(false);
                    video.Add(count);
                    failures = count > 0 ? 0 : failures;
                    if (IsOver(video))
                    {
                        return;
                    }

                    if (count < rest.Length)
                    {
                        throw new IOException("The connection ended early.");
                    }

                    while (MustGiveWay(video))
                    {
                        patience.CancelAfter(LongestWait);
                        await Task.Delay(50).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
            {
                failures++;
                Trace.TraceInformation($"A video stopped loading: {(ex as HttpRequestException)?.StatusCode.ToString() ?? ex.GetType().Name}");
                await Task.Delay(500).ConfigureAwait(false);
            }
        }

        lock (_lock)
        {
            video.SetFailed(true);
            video.IsLoading = false;
            ContinueNext(after: video);
        }
    }

    /// <summary>Whether it is whole, or something else matters more now. Then it goes on from there when it is asked for again.</summary>
    private bool IsOver(LoadingVideo video)
    {
        lock (_lock)
        {
            var isOver = video.IsWhole || !IsWanted(video);
            video.IsLoading = !isOver;
            ContinueNext(after: video);
            return isOver;
        }
    }

    private void ContinueNext(LoadingVideo after)
    {
        if (_next is not null && _next != after)
        {
            Start(_next);
        }
    }
}
