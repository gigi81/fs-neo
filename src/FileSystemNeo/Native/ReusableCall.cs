namespace FileSystemNeo.Native;

/// <summary>A blocking function that runs on the thread pool. Every thread keeps one of these for its next call.</summary>
/// <typeparam name="TState">What the function needs. With it, the function can be static, which does not allocate.</typeparam>
/// <typeparam name="TResult">What the function returns.</typeparam>
internal sealed class ReusableCall<TState, TResult> : ReusableOperation<TResult>, IThreadPoolWorkItem
{
    [ThreadStatic]
    private static ReusableCall<TState, TResult>? _idle;

    // For threads that start calls but do not get the results, as others continue after them.
    private static ReusableCall<TState, TResult>? _sharedIdle;

    private TState? _state;
    private Func<TState, TResult>? _function;
    private CancellationToken _cancellationToken;

    private ReusableCall()
    {
    }

    public static ValueTask<TResult> Start(TState state, Func<TState, TResult> function, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled<TResult>(cancellationToken);
        }

        var call = _idle ?? Interlocked.Exchange(ref _sharedIdle, null) ?? new ReusableCall<TState, TResult>();
        _idle = null;
        call._state = state;
        call._function = function;
        call._cancellationToken = cancellationToken;
        var result = new ValueTask<TResult>(call, call.Version);
        ThreadPool.UnsafeQueueUserWorkItem(call, preferLocal: true);
        return result;
    }

    void IThreadPoolWorkItem.Execute()
    {
        TResult? result = default;
        Exception? exception = null;
        try
        {
            _cancellationToken.ThrowIfCancellationRequested();
            result = _function!(_state!);
        }
        catch (Exception e)
        {
            exception = e;
        }

        // Do not keep anything alive while waiting to be used again.
        _state = default;
        _function = null;
        _cancellationToken = default;
        if (exception is null)
        {
            Complete(result!);
        }
        else
        {
            Fail(exception);
        }
    }

    protected override void Recycle()
    {
        if (_idle is null)
        {
            _idle = this;
        }
        else
        {
            Volatile.Write(ref _sharedIdle, this);
        }
    }
}
