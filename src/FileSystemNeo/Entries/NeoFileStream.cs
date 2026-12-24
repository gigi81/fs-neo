using System.Runtime.CompilerServices;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;

namespace FileSystemNeo.Entries;

/// <summary>An unbuffered stream. It keeps its own position, so the one kept by the OS is never used for seekable files.</summary>
internal sealed class NeoFileStream(NativeFile file, FileOpenOptions options) : Stream
{
    private readonly bool _canRead = options.Access.HasFlag(FileOpenAccess.Read);
    private readonly bool _canWrite = options.Access.HasFlag(FileOpenAccess.Write);
    private readonly bool _canSeek = options.Mode != FileOpenMode.Append && file.CanSeek;
    private long _position;
    private bool _disposed;

    public override bool CanRead => _canRead && !_disposed;

    public override bool CanWrite => _canWrite && !_disposed;

    public override bool CanSeek => _canSeek && !_disposed;

    public override long Length
    {
        get
        {
            EnsureSeekable();
            return file.GetLength();
        }
    }

    public override long Position
    {
        get
        {
            EnsureSeekable();
            return _position;
        }

        set
        {
            EnsureSeekable();
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        EnsureSeekable();
        var start = origin switch
        {
            SeekOrigin.Begin => 0,
            SeekOrigin.Current => _position,
            SeekOrigin.End => file.GetLength(),
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };
        var position = checked(start + offset);
        if (position < 0)
        {
            throw new IOException("Cannot seek before the beginning of the file.");
        }

        return _position = position;
    }

    public override void SetLength(long value)
    {
        EnsureSeekable();
        EnsureWritable();
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        file.SetLength(value);
        _position = Math.Min(_position, value);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        EnsureReadable();
        if (buffer.IsEmpty)
        {
            return 0;
        }

        var count = file.Read(buffer, _position);
        _position += count;
        return count;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        EnsureReadable();
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled<int>(cancellationToken);
        }

        return buffer.IsEmpty ? ValueTask.FromResult(0) : ReadCore(buffer, cancellationToken);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        Write(buffer.AsSpan(offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        EnsureWritable();
        if (!buffer.IsEmpty)
        {
            file.Write(buffer, _position);
            _position += buffer.Length;
        }
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        EnsureWritable();
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled(cancellationToken);
        }

        return buffer.IsEmpty ? ValueTask.CompletedTask : WriteCore(buffer, cancellationToken);
    }

    public override void Flush() => EnsureOpen(); // Nothing is ever buffered here.

    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        EnsureOpen();
        return cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Task.CompletedTask;
    }

    public override async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;
            await file.DisposeAsync().ConfigureAwait(false);
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    protected override void Dispose(bool disposing)
    {
        // No finalizer is needed: the native handle has its own.
        if (disposing && !_disposed)
        {
            _disposed = true;
            file.Dispose();
        }

        base.Dispose(disposing);
    }

    // Like for any ValueTask, the results of these can only be awaited once, which is what allows not to allocate them.

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    private async ValueTask<int> ReadCore(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var count = await file.ReadAsync(buffer, _position, cancellationToken).ConfigureAwait(false);
        _position += count;
        return count;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder))]
    private async ValueTask WriteCore(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
    {
        await file.WriteAsync(buffer, _position, cancellationToken).ConfigureAwait(false);
        _position += buffer.Length;
    }

    private void EnsureOpen() => ObjectDisposedException.ThrowIf(_disposed, this);

    private void EnsureReadable()
    {
        EnsureOpen();
        if (!_canRead)
        {
            throw new NotSupportedException("The stream is not readable.");
        }
    }

    private void EnsureWritable()
    {
        EnsureOpen();
        if (!_canWrite)
        {
            throw new NotSupportedException("The stream is not writable.");
        }
    }

    private void EnsureSeekable()
    {
        EnsureOpen();
        if (!_canSeek)
        {
            throw new NotSupportedException("The stream is not seekable.");
        }
    }
}
