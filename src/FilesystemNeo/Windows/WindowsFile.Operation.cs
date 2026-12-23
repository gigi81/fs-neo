using System.Buffers;
using System.Runtime.InteropServices;

namespace FilesystemNeo.Windows;

internal sealed partial class WindowsFile
{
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
