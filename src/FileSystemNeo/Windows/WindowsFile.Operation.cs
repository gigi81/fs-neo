using System.Buffers;
using System.Runtime.InteropServices;
using FileSystemNeo.Native;

namespace FileSystemNeo.Windows;

internal sealed partial class WindowsFile
{
    /// <summary>A single asynchronous read or write.</summary>
    /// <remarks>
    /// The native structure must outlive both the completion and any attempt to cancel. These run concurrently with
    /// <see cref="Start"/>, so whichever finishes last between it and the completion does the cleanup.
    /// </remarks>
    private sealed unsafe class Operation : ReusableOperation<int>, IDisposable
    {
        private readonly WindowsFile _file;
        private readonly PreAllocatedOverlapped _preallocated;
        private MemoryHandle _pin;
        private NativeOverlapped* _overlapped;
        private CancellationToken _cancellationToken;
        private CancellationTokenRegistration _registration;
        private int _references;
        private bool _write;
        private int _error;
        private int _count;

        public Operation(WindowsFile file)
        {
            _file = file;
            _preallocated = PreAllocatedOverlapped.UnsafeCreate(OnCompleted, this, null);
        }

        public ValueTask<int> Start(ReadOnlyMemory<byte> buffer, long offset, bool write, CancellationToken cancellationToken)
        {
            _references = 2;
            _write = write;
            _error = 0;
            _count = 0;
            _cancellationToken = cancellationToken;
            var result = new ValueTask<int>(this, Version);
            try
            {
                _pin = buffer.Pin();
                _overlapped = _file._boundHandle.AllocateNativeOverlapped(_preallocated);
                _file.SetOffset(_overlapped, offset, write);
                var succeeded = write
                    ? Kernel32.WriteFile(_file._handle, (byte*)_pin.Pointer, (uint)buffer.Length, null, _overlapped)
                    : Kernel32.ReadFile(_file._handle, (byte*)_pin.Pointer, (uint)buffer.Length, null, _overlapped);
                if (succeeded == 0 && Marshal.GetLastPInvokeError() is var error and not Win32Error.IoPending)
                {
                    // It never started, so there will be no completion.
                    _error = error;
                    Finish();
                    return result;
                }
            }
            catch
            {
                Free();
                Dispose();
                throw;
            }

            // From here on a completion is guaranteed, even if the call succeeded immediately.
            _registration = cancellationToken.UnsafeRegister(static state => ((Operation)state!).Cancel(), this);
            Release();
            return result;
        }

        public void Dispose() => _preallocated.Dispose();

        protected override void Recycle()
        {
            // The file only keeps one.
            if (Interlocked.CompareExchange(ref _file._idleOperation, this, null) is not null)
            {
                Dispose();
            }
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
                _ = Kernel32.CancelIoEx(_file._handle, _overlapped);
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
            _registration = default;
            Free();
            var cancellationToken = _cancellationToken;
            _cancellationToken = default;
            if (_error == 0)
            {
                Complete(_count);
            }
            else if (IsEndOfFile(_error, _write))
            {
                Complete(0);
            }
            else if (_error == Win32Error.OperationAborted && cancellationToken.IsCancellationRequested)
            {
                Fail(new OperationCanceledException(cancellationToken));
            }
            else
            {
                Fail(_file.Error(_error));
            }
        }

        private void Free()
        {
            if (_overlapped != null)
            {
                _file._boundHandle.FreeNativeOverlapped(_overlapped);
                _overlapped = null;
            }

            _pin.Dispose();
            _pin = default;
        }
    }
}
