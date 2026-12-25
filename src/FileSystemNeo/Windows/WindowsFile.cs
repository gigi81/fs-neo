using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FileSystemNeo.Native;

namespace FileSystemNeo.Windows;

/// <summary>A file opened for overlapped I/O, whose completions are delivered by the thread pool.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsFile : NativeFile
{
    private readonly WindowsFileSystem _fileSystem;
    private readonly WindowsHandle _handle;
    private readonly ThreadPoolBoundHandle _boundHandle;
    private readonly string _path;
    private readonly bool _append;

    /// <summary>The one to use next, unless it is being used: most files are read or written by one operation at a time.</summary>
    private Operation? _idleOperation;

    /// <remarks>Takes ownership of the handle only if it succeeds.</remarks>
    public WindowsFile(WindowsFileSystem fileSystem, WindowsHandle handle, string path, bool append)
    {
        _fileSystem = fileSystem;
        _handle = handle;
        _path = path;
        _append = append;
        CanSeek = Kernel32.GetFileType(handle) == Kernel32.FILE_TYPE_DISK;
        _boundHandle = ThreadPoolBoundHandle.BindHandle(handle);
    }

    public override bool CanSeek { get; }

    public override long GetLength() =>
        Kernel32.GetFileSize(_handle, out var size) != 0 ? size : throw Error(Marshal.GetLastPInvokeError());

    public override void SetLength(long length)
    {
        if (Kernel32.SetFileInformation(_handle, Kernel32.FileEndOfFileInfo, in length, sizeof(long)) == 0)
        {
            throw Error(Marshal.GetLastPInvokeError());
        }
    }

    public override void FlushToDisk()
    {
        if (Kernel32.FlushFileBuffers(_handle) == 0)
        {
            throw Error(Marshal.GetLastPInvokeError());
        }
    }

    public override unsafe int Read(Span<byte> buffer, long offset)
    {
        fixed (byte* pointer = buffer)
        {
            return RunBlocking(pointer, buffer.Length, offset, write: false);
        }
    }

    public override unsafe void Write(ReadOnlySpan<byte> buffer, long offset)
    {
        while (!buffer.IsEmpty)
        {
            int count;
            fixed (byte* pointer = buffer)
            {
                count = RunBlocking(pointer, buffer.Length, offset, write: true);
            }

            EnsureProgress(count);
            buffer = buffer[count..];
            offset += count;
        }
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, long offset, CancellationToken cancellationToken) =>
        StartOperation(buffer, offset, write: false, cancellationToken);

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder))]
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, long offset, CancellationToken cancellationToken)
    {
        while (!buffer.IsEmpty)
        {
            var count = await StartOperation(buffer, offset, write: true, cancellationToken).ConfigureAwait(false);
            EnsureProgress(count);
            buffer = buffer[count..];
            offset += count;
        }
    }

    public override void Dispose()
    {
        _boundHandle.Dispose();
        _handle.Dispose();
        Interlocked.Exchange(ref _idleOperation, null)?.Dispose();
    }

    private ValueTask<int> StartOperation(
        ReadOnlyMemory<byte> buffer, long offset, bool write, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
            ? ValueTask.FromCanceled<int>(cancellationToken)
            : (Interlocked.Exchange(ref _idleOperation, null) ?? new Operation(this)).Start(buffer, offset, write, cancellationToken);

    private void EnsureProgress(int count)
    {
        if (count == 0)
        {
            throw Error(Win32Error.HandleDiskFull);
        }
    }

    private unsafe void SetOffset(NativeOverlapped* overlapped, long offset, bool write)
    {
        // An offset of all ones means the end of the file.
        var actual = write && _append ? -1 : CanSeek ? offset : 0;
        overlapped->OffsetLow = (int)actual;
        overlapped->OffsetHigh = (int)(actual >> 32);
    }

    private unsafe int RunBlocking(byte* buffer, int length, long offset, bool write)
    {
        using var completed = new ManualResetEvent(false);
        var overlapped = default(NativeOverlapped);
        SetOffset(&overlapped, offset, write);

        // Setting the lowest bit prevents the completion from being delivered to the thread pool too.
        overlapped.EventHandle = completed.SafeWaitHandle.DangerousGetHandle() | 1;

        var succeeded = write
            ? Kernel32.WriteFile(_handle, buffer, (uint)length, null, &overlapped)
            : Kernel32.ReadFile(_handle, buffer, (uint)length, null, &overlapped);
        var error = succeeded != 0 ? 0 : Marshal.GetLastPInvokeError();
        uint count = 0;
        if (error is 0 or Win32Error.IoPending)
        {
            error = Kernel32.GetOverlappedResult(_handle, &overlapped, &count, wait: 1) != 0
                ? 0
                : Marshal.GetLastPInvokeError();
        }

        return error == 0 ? (int)count : IsEndOfFile(error, write) ? 0 : throw Error(error);
    }

    private static bool IsEndOfFile(int error, bool write) =>
        !write && error is Win32Error.HandleEof or Win32Error.BrokenPipe;

    private Exception Error(int error) => _fileSystem.NativeError(error, _path);
}
