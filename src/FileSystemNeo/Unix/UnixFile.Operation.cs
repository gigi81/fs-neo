using FileSystemNeo.Native;

namespace FileSystemNeo.Unix;

internal sealed partial class UnixFile
{
    /// <summary>A read or write that runs on the thread pool.</summary>
    private sealed class Operation(UnixFile file) : ReusableOperation<int>, IThreadPoolWorkItem
    {
        private Memory<byte> _destination;
        private ReadOnlyMemory<byte> _source;
        private long _offset;
        private CancellationToken _cancellationToken;
        private bool _write;

        public ValueTask<int> Read(Memory<byte> buffer, long offset, CancellationToken cancellationToken)
        {
            _destination = buffer;
            return new ValueTask<int>(this, Start(offset, write: false, cancellationToken));
        }

        public ValueTask Write(ReadOnlyMemory<byte> buffer, long offset, CancellationToken cancellationToken)
        {
            _source = buffer;
            return new ValueTask(this, Start(offset, write: true, cancellationToken));
        }

        void IThreadPoolWorkItem.Execute()
        {
            var count = 0;
            Exception? exception = null;
            try
            {
                _cancellationToken.ThrowIfCancellationRequested();
                if (_write)
                {
                    file.Write(_source.Span, _offset);
                }
                else
                {
                    count = file.Read(_destination.Span, _offset);
                }
            }
            catch (Exception e)
            {
                exception = e;
            }

            // Do not keep the buffers alive while waiting to be used again.
            _destination = default;
            _source = default;
            _cancellationToken = default;
            if (exception is null)
            {
                Complete(count);
            }
            else
            {
                Fail(exception);
            }
        }

        protected override void Recycle() => Volatile.Write(ref file._idleOperation, this);

        private short Start(long offset, bool write, CancellationToken cancellationToken)
        {
            _offset = offset;
            _write = write;
            _cancellationToken = cancellationToken;
            var version = Version;
            ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: true);
            return version;
        }
    }
}
