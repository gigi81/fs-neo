using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FilesystemNeo.Native;

namespace FilesystemNeo.Windows;

/// <summary>A file opened for overlapped I/O, whose completions are delivered by the thread pool.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsFile : NativeFile
{
    private readonly WindowsFilesystem _fileSystem;
    private readonly WindowsHandle _handle;
    private readonly ThreadPoolBoundHandle _boundHandle;
    private readonly string _path;
    private readonly bool _append;

    /// <remarks>Takes ownership of the handle only if it succeeds.</remarks>
    public WindowsFile(WindowsFilesystem fileSystem, WindowsHandle handle, string path, bool append)
    {
        _fileSystem = fileSystem;
        _handle = handle;
        _path = path;
        _append = append;
        CanSeek = Kernel32.GetFileType(handle) == Kernel32.FILE_TYPE_DISK;
        _boundHandle = ThreadPoolBoundHandle.BindHandle(handle);
    }

    public override bool CanSeek { get; }

    public override unsafe long GetLength()
    {
        long size;
        return Kernel32.GetFileSize(_handle, &size) != 0 ? size : throw Error(Marshal.GetLastPInvokeError());
    }

    public override unsafe void SetLength(long length)
    {
        if (Kernel32.SetFileInformation(_handle, Kernel32.FileEndOfFileInfo, &length, sizeof(long)) == 0)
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
        new(new Operation(this, buffer, offset, write: false, cancellationToken).Start());

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, long offset, CancellationToken cancellationToken)
    {
        while (!buffer.IsEmpty)
        {
            var count = await new Operation(this, buffer, offset, write: true, cancellationToken).Start().ConfigureAwait(false);
            EnsureProgress(count);
            buffer = buffer[count..];
            offset += count;
        }
    }

    public override void Dispose()
    {
        _boundHandle.Dispose();
        _handle.Dispose();
    }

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

    /// <summary>A single asynchronous read or write.</summary>
    /// <remarks>
    /// The native structure must outlive both the completion and any attempt to cancel. These run concurrently with
    /// <see cref="Start"/>, so whichever finishes last between it and the completion does the cleanup.
    /// </remarks>
    private sealed unsafe class Operation(
        WindowsFile file, ReadOnlyMemory<byte> buffer, long offset, bool write, CancellationToken cancellationToken)
    {
        private readonly TaskCompletionSource<int> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private MemoryHandle _pin;
        private NativeOverlapped* _overlapped;
        private CancellationTokenRegistration _registration;
        private int _references = 2;
        private int _error;
        private int _count;

        public Task<int> Start()
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled<int>(cancellationToken);
            }

            _pin = buffer.Pin();
            try
            {
                _overlapped = file._boundHandle.AllocateNativeOverlapped(OnCompleted, this, null);
                file.SetOffset(_overlapped, offset, write);
                var succeeded = write
                    ? Kernel32.WriteFile(file._handle, (byte*)_pin.Pointer, (uint)buffer.Length, null, _overlapped)
                    : Kernel32.ReadFile(file._handle, (byte*)_pin.Pointer, (uint)buffer.Length, null, _overlapped);
                if (succeeded == 0 && Marshal.GetLastPInvokeError() is var error and not Win32Error.IoPending)
                {
                    // It never started, so there will be no completion.
                    _error = error;
                    Finish();
                    return _result.Task;
                }
            }
            catch
            {
                Free();
                throw;
            }

            // From here on a completion is guaranteed, even if the call succeeded immediately.
            _registration = cancellationToken.UnsafeRegister(static state => ((Operation)state!).Cancel(), this);
            Release();
            return _result.Task;
        }

        private static void OnCompleted(uint error, uint count, NativeOverlapped* overlapped)
        {
            var operation = (Operation)ThreadPoolBoundHandle.GetNativeOverlappedState(overlapped)!;
            operation._error = (int)error;
            operation._count = (int)count;
            operation.Release();
        }

        private void Cancel()
        {
            try
            {
                // If it fails there is nothing to cancel anymore.
                _ = Kernel32.CancelIoEx(file._handle, _overlapped);
            }
            catch (ObjectDisposedException)
            {
                // Closing the file already did it.
            }
        }

        private void Release()
        {
            if (Interlocked.Decrement(ref _references) == 0)
            {
                Finish();
            }
        }

        private void Finish()
        {
            _registration.Dispose(); // Waits for Cancel, if it is running.
            Free();
            if (_error == 0)
            {
                _result.SetResult(_count);
            }
            else if (IsEndOfFile(_error, write))
            {
                _result.SetResult(0);
            }
            else if (_error == Win32Error.OperationAborted && cancellationToken.IsCancellationRequested)
            {
                _result.SetCanceled(cancellationToken);
            }
            else
            {
                _result.SetException(file.Error(_error));
            }
        }

        private void Free()
        {
            if (_overlapped != null)
            {
                file._boundHandle.FreeNativeOverlapped(_overlapped);
                _overlapped = null;
            }

            _pin.Dispose();
        }
    }
}
