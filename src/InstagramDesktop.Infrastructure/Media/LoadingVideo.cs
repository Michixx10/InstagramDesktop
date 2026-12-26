namespace InstagramDesktop.Infrastructure.Media;

/// <summary>A video in memory that can be read while the rest of it still loads. <see cref="VideoLoader"/> fills it.</summary>
public sealed class LoadingVideo(Uri address)
{
    private readonly Lock _lock = new();
    private TaskCompletionSource _change = NewChange();
    private byte[] _data = [];
    private int _loaded;
    private long _read;
    private bool _hasFailed;

    public Uri Address => address;

    /// <summary>It plays away from the page it came from, so it loads to its end whatever is on screen.</summary>
    public bool IsNeeded { get; set; }

    internal bool IsLoading { get; set; }

    public int Loaded
    {
        get
        {
            lock (_lock)
            {
                return _loaded;
            }
        }
    }

    /// <summary>How much is here beyond what the player asked for.</summary>
    internal long Ahead
    {
        get
        {
            lock (_lock)
            {
                return _loaded - _read;
            }
        }
    }

    public bool IsWhole
    {
        get
        {
            lock (_lock)
            {
                return _data.Length > 0 && _loaded == _data.Length;
            }
        }
    }

    /// <summary>Waits until its first bytes are here, or all of it if it is shorter.</summary>
    /// <returns>False if it could not be loaded.</returns>
    public async Task<bool> WaitForAsync(long bytes, CancellationToken cancel = default)
    {
        while (true)
        {
            Task change;
            lock (_lock)
            {
                if (_data.Length > 0 && _loaded >= Math.Min(bytes, _data.Length))
                {
                    return true;
                }

                if (_hasFailed)
                {
                    return false;
                }

                change = _change.Task;
            }

            await change.WaitAsync(cancel).ConfigureAwait(false);
        }
    }

    /// <summary>Reads it from the start. Reading what is not here yet waits for it.</summary>
    public Stream Open() => new Reader(this);

    /// <summary>The part that comes next, to be filled.</summary>
    internal Memory<byte> Rest(int length, int most)
    {
        lock (_lock)
        {
            if (_data.Length == 0)
            {
                _data = GC.AllocateUninitializedArray<byte>(length);
            }

            return _data.AsMemory(_loaded, Math.Min(most, _data.Length - _loaded));
        }
    }

    internal void Add(int count) => Change(() => _loaded += count);

    internal void SetFailed(bool hasFailed) => Change(() => _hasFailed = hasFailed);

    private static TaskCompletionSource NewChange() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void Change(Action change)
    {
        TaskCompletionSource before;
        lock (_lock)
        {
            change();
            (before, _change) = (_change, NewChange());
        }

        before.SetResult();
    }

    private sealed class Reader(LoadingVideo video) : Stream
    {
        private readonly CancellationTokenSource _closed = new();

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => video._data.Length;

        public override long Position { get; set; }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var position = Position;
            if (position >= Length || buffer.IsEmpty)
            {
                return 0;
            }

            lock (video._lock)
            {
                video._read = position + buffer.Length;
            }

            using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closed.Token);
            if (!await video.WaitForAsync(position + 1, either.Token).ConfigureAwait(false))
            {
                throw new IOException("The rest of the video could not be loaded.");
            }

            var count = (int)Math.Min(buffer.Length, video.Loaded - position);
            video._data.AsMemory((int)position, count).CopyTo(buffer);
            Position = position + count;
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override long Seek(long offset, SeekOrigin origin) => Position = offset + origin switch
        {
            SeekOrigin.Current => Position,
            SeekOrigin.End => Length,
            _ => 0,
        };

        public override void Flush()
        {
        }

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _closed.Cancel();
            base.Dispose(disposing);
        }
    }
}
