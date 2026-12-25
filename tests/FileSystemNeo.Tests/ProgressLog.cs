using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

/// <summary>Remembers the progress and, unlike <see cref="Progress{T}"/>, reacts while the operation waits.</summary>
internal sealed class ProgressLog(Action<CopyProgress>? react = null) : IProgress<CopyProgress>
{
    public List<CopyProgress> Reports { get; } = [];

    public void Report(CopyProgress value)
    {
        Reports.Add(value);
        react?.Invoke(value);
    }
}
