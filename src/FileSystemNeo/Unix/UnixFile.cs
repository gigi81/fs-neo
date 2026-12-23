using System.Runtime.InteropServices;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;

namespace FileSystemNeo.Unix;

/// <remarks>
/// Unix has no portable asynchronous I/O for regular files, so the asynchronous methods make blocking calls from the
/// thread pool. This means that cancellation is only observed before a call starts.
/// </remarks>
internal sealed unsafe class UnixFile(
    UnixFileSystem fileSystem, DescriptorHandle handle, string path, bool isRegular, bool append) : NativeFile
{
    public override bool CanSeek => isRegular;

    public DescriptorHandle Handle => handle;

    public override long GetLength() => fileSystem.StatOpenFile(handle, path).Size;

    public override void SetLength(long length)
    {
        while (Libc.Truncate(handle, length) != 0)
        {
            ThrowUnlessInterrupted();
        }
    }

    public override int Read(Span<byte> buffer, long offset)
    {
        fixed (byte* pointer = buffer)
        {
            while (true)
            {
                var count = isRegular
                    ? Libc.PositionedRead(handle, pointer, (nuint)buffer.Length, offset)
                    : Libc.Read(handle, pointer, (nuint)buffer.Length);
                if (count >= 0)
                {
                    return (int)count;
                }

                ThrowUnlessInterrupted();
            }
        }
    }

    public override void Write(ReadOnlySpan<byte> buffer, long offset)
    {
        while (!buffer.IsEmpty)
        {
            nint count;
            fixed (byte* pointer = buffer)
            {
                count = isRegular && !append
                    ? Libc.PositionedWrite(handle, pointer, (nuint)buffer.Length, offset)
                    : Libc.Write(handle, pointer, (nuint)buffer.Length);
            }

            if (count < 0)
            {
                ThrowUnlessInterrupted();
                continue;
            }

            if (count == 0)
            {
                throw new FileSystemException(FileSystemError.Unknown, $"Nothing could be written: '{path}'.", path);
            }

            buffer = buffer[(int)count..];
            offset += count;
        }
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, long offset, CancellationToken cancellationToken) =>
        new(Task.Run(() => Read(buffer.Span, offset), cancellationToken));

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, long offset, CancellationToken cancellationToken) =>
        new(Task.Run(() => Write(buffer.Span, offset), cancellationToken));

    public override void Dispose() => handle.Dispose();

    private void ThrowUnlessInterrupted()
    {
        var error = Marshal.GetLastPInvokeError();
        if (error != Errno.EINTR)
        {
            throw fileSystem.NativeError(error, path);
        }
    }
}
