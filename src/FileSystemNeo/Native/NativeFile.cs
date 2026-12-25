namespace FileSystemNeo.Native;

/// <summary>An open file. Offsets are ignored by files that are not seekable or were opened for appending.</summary>
internal abstract class NativeFile : IDisposable, IAsyncDisposable
{
    public abstract bool CanSeek { get; }

    public abstract long GetLength();

    public abstract void SetLength(long length);

    /// <summary>Waits until everything that was written, by anybody, is on the disk.</summary>
    public abstract void FlushToDisk();

    public abstract int Read(Span<byte> buffer, long offset);

    public abstract void Write(ReadOnlySpan<byte> buffer, long offset);

    public abstract ValueTask<int> ReadAsync(Memory<byte> buffer, long offset, CancellationToken cancellationToken);

    public abstract ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, long offset, CancellationToken cancellationToken);

    public abstract void Dispose();

    // Closing can block, notably on network filesystems.
    public virtual ValueTask DisposeAsync() => new(Task.Run(Dispose));
}
