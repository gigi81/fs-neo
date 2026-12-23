namespace FilesystemNeo.Native;

internal enum EntryKind
{
    File,
    Directory,
    Link,
    Other,
}

internal readonly record struct EntryStat(
    EntryKind Kind, long Size, DateTimeOffset Modified, DateTimeOffset Accessed, DateTimeOffset? Created);

/// <param name="Name">The name.</param>
/// <param name="Kind">The type, without following links.</param>
/// <param name="Size">The size, when listing the directory was enough to know it.</param>
internal readonly record struct ListedEntry(string Name, EntryKind Kind, long? Size);

internal enum OpenMode
{
    Read,
    Write,
    Truncate,
    CreateNew,
    Append,
    ReadWrite,
}

/// <summary>An open directory listing. Not thread safe.</summary>
internal abstract class DirectoryReader : IDisposable
{
    /// <summary>Gets the next entry other than <c>.</c> and <c>..</c>, blocking the caller.</summary>
    public abstract bool TryRead(out ListedEntry entry);

    public abstract void Dispose();
}

/// <summary>An open file. Offsets are ignored by files that are not seekable or were opened for appending.</summary>
internal abstract class NativeFile : IDisposable
{
    public abstract bool CanSeek { get; }

    public abstract long GetLength();

    public abstract void SetLength(long length);

    public abstract int Read(Span<byte> buffer, long offset);

    public abstract void Write(ReadOnlySpan<byte> buffer, long offset);

    public abstract ValueTask<int> ReadAsync(Memory<byte> buffer, long offset, CancellationToken cancellationToken);

    public abstract ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, long offset, CancellationToken cancellationToken);

    public abstract void Dispose();
}
