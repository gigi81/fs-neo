using System.Threading.Tasks.Sources;

namespace FileSystemNeo.Native;

/// <summary>
/// An asynchronous operation that can be used again once its result was taken, so that most of them allocate nothing.
/// </summary>
/// <typeparam name="T">The type of the result.</typeparam>
internal abstract class ReusableOperation<T> : IValueTaskSource<T>, IValueTaskSource
{
    // Continuations run where the operation completes, which is always the thread pool.
    private ManualResetValueTaskSourceCore<T> _source;

    protected short Version => _source.Version;

    public ValueTaskSourceStatus GetStatus(short token) => _source.GetStatus(token);

    public void OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags) =>
        _source.OnCompleted(continuation, state, token, flags);

    public T GetResult(short token)
    {
        // Whoever awaits twice gets an exception here, before being able to disturb the next use.
        if (_source.GetStatus(token) == ValueTaskSourceStatus.Pending)
        {
            throw new InvalidOperationException("The operation is not complete.");
        }

        try
        {
            return _source.GetResult(token);
        }
        finally
        {
            _source.Reset();
            Recycle();
        }
    }

    void IValueTaskSource.GetResult(short token) => GetResult(token);

    /// <summary>Called when nobody is using this anymore.</summary>
    protected abstract void Recycle();

    // Nothing of this object can be touched after these, as it may be in use again.

    protected void Complete(T result) => _source.SetResult(result);

    protected void Fail(Exception exception) => _source.SetException(exception);
}
