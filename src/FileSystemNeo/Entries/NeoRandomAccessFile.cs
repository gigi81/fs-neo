using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;

namespace FileSystemNeo.Entries;

internal sealed class NeoRandomAccessFile(BaseFileSystem fileSystem, NativeFile file, FileOpenAccess access) : IRandomAccessFile
{
    private bool _disposed;

    public ValueTask<long> GetLength(CancellationToken cancellationToken = default)
    {
        EnsureOpen();
        return fileSystem.Run(file, static file => file.GetLength(), cancellationToken);
    }

    public Task SetLength(long length, CancellationToken cancellationToken = default)
    {
        EnsureWritable();
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        return fileSystem.Run(() => file.SetLength(length), cancellationToken);
    }

    public ValueTask<int> Read(Memory<byte> buffer, long offset, CancellationToken cancellationToken = default)
    {
        EnsureOpen();
        if (!access.HasFlag(FileOpenAccess.Read))
        {
            throw new NotSupportedException("The file was not opened for reading.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled<int>(cancellationToken);
        }

        return buffer.IsEmpty ? ValueTask.FromResult(0) : file.ReadAsync(buffer, offset, cancellationToken);
    }

    public ValueTask Write(ReadOnlyMemory<byte> buffer, long offset, CancellationToken cancellationToken = default)
    {
        EnsureWritable();
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled(cancellationToken);
        }

        return buffer.IsEmpty ? ValueTask.CompletedTask : file.WriteAsync(buffer, offset, cancellationToken);
    }

    public Task Flush(CancellationToken cancellationToken = default)
    {
        EnsureWritable();
        return fileSystem.Run(file.FlushToDisk, cancellationToken);
    }

    public ValueTask DisposeAsync() => Interlocked.Exchange(ref _disposed, true) ? ValueTask.CompletedTask : file.DisposeAsync();

    private void EnsureOpen() => ObjectDisposedException.ThrowIf(_disposed, this);

    private void EnsureWritable()
    {
        EnsureOpen();
        if (!access.HasFlag(FileOpenAccess.Write))
        {
            throw new NotSupportedException("The file was not opened for writing.");
        }
    }
}
