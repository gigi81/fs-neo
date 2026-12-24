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
    ValueTask Write(ReadOnlyMemory<byte> buffer, long offset, CancellationToken cancellationToken = default);
}
