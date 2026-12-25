using FileSystemNeo.Native;

namespace FileSystemNeo.Virtual;

/// <param name="fileSystem">The owner of the file.</param>
/// <param name="file">The file, already locked.</param>
/// <param name="lower">The lower file opened for reading, if any of its content could be needed.</param>
/// <param name="exclusive">How the file was locked.</param>
/// <param name="append">Whether to write at the end only.</param>
internal sealed class VirtualOpenFile(
    VirtualFileSystem fileSystem, VirtualFile file, NativeFile? lower, bool exclusive, bool append) : NativeFile
{
    private bool _isClosed;

    public override bool CanSeek => true;

    public override long GetLength()
    {
        lock (file.Gate)
        {
            return file.Content?.Length ?? lower!.GetLength();
        }
    }

    public override void SetLength(long length)
    {
        lock (file.Gate)
        {
            GetContentToChange().SetLength(length);
        }
    }

    public override void FlushToDisk()
    {
    }

    public override int Read(Span<byte> buffer, long offset)
    {
        lock (file.Gate)
        {
            if (file.Content is { } content)
            {
                return content.Read(buffer, offset, lower);
            }
        }

        return lower!.Read(buffer, offset);
    }

    public override void Write(ReadOnlySpan<byte> buffer, long offset)
    {
        lock (file.Gate)
        {
            var content = GetContentToChange();
            content.Write(buffer, append ? content.Length : offset, lower);
        }
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, long offset, CancellationToken cancellationToken)
    {
        bool isUnchanged;
        lock (file.Gate)
        {
            isUnchanged = file.Content is null;
            if (file.Content is { NeedsLower: false } content)
            {
                return ValueTask.FromResult(content.Read(buffer.Span, offset, null));
            }
        }

        return isUnchanged
            ? lower!.ReadAsync(buffer, offset, cancellationToken)
            : new ValueTask<int>(Task.Run(() => Read(buffer.Span, offset), cancellationToken));
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, long offset, CancellationToken cancellationToken)
    {
        lock (file.Gate)
        {
            if (file.Content is { NeedsLower: false })
            {
                Write(buffer.Span, offset);
                return ValueTask.CompletedTask;
            }
        }

        return new ValueTask(Task.Run(() => Write(buffer.Span, offset), cancellationToken));
    }

    public override void Dispose()
    {
        if (!Interlocked.Exchange(ref _isClosed, true))
        {
            lower?.Dispose();
            fileSystem.Close(file, exclusive);
        }
    }

    public override ValueTask DisposeAsync()
    {
        if (lower is not null)
        {
            return base.DisposeAsync();
        }

        Dispose();
        return ValueTask.CompletedTask;
    }

    private PagedContent GetContentToChange()
    {
        file.Modified = DateTimeOffset.UtcNow;
        return file.Content ??= new PagedContent(lower!.GetLength());
    }
}
