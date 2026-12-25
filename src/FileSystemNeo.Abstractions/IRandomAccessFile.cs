namespace FileSystemNeo.Abstractions;

/// <summary>An open file without a current position. Unlike a stream, it supports many operations at the same time.</summary>
/// <remarks>Dispose it only after all the operations have completed.</remarks>
public interface IRandomAccessFile : IAsyncDisposable
{
    /// <summary>Gets the length in bytes.</summary>
    ValueTask<long> GetLength(CancellationToken cancellationToken = default);

    /// <summary>Changes the length. What is added is made of zeros.</summary>
    /// <exception cref="NotSupportedException">The file was not opened for writing.</exception>
    Task SetLength(long length, CancellationToken cancellationToken = default);

    /// <summary>Reads some bytes, starting from an offset.</summary>
    /// <returns>
    /// How many bytes were read. It can be less than the size of the buffer, and is zero only at the end of the file.
    /// </returns>
    /// <exception cref="NotSupportedException">The file was not opened for reading.</exception>
    ValueTask<int> Read(Memory<byte> buffer, long offset, CancellationToken cancellationToken = default);

    /// <summary>Writes the whole buffer, starting from an offset. The file grows if needed.</summary>
    /// <exception cref="NotSupportedException">The file was not opened for writing.</exception>
    /// <remarks>
    /// Not atomic: others can see a part of it, and after a failure or a cancellation any part of it can have been written. When
    /// it completes, everybody sees the new content, but the OS may still have to write it to the disk: see <see cref="Flush"/>.
    /// </remarks>
    ValueTask Write(ReadOnlyMemory<byte> buffer, long offset, CancellationToken cancellationToken = default);

    /// <summary>Waits until everything that was written is on the disk, so that not even a power failure can take it back.</summary>
    /// <remarks>
    /// Slow: from a fraction of a millisecond to tens of them. As far as the disk tells the truth. For a new file, its name in the
    /// directory may still not be there. Does nothing for the filesystems in memory.
    /// </remarks>
    /// <exception cref="NotSupportedException">The file was not opened for writing.</exception>
    /// <exception cref="FileSystemException">Something could not be written. It is not possible to tell what.</exception>
    Task Flush(CancellationToken cancellationToken = default);
}
