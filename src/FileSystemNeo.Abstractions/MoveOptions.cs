namespace FileSystemNeo.Abstractions;

/// <summary>How to move a file or directory. By default, anywhere, but without replacing anything.</summary>
public sealed record MoveOptions
{
    /// <summary>Whether to replace an existing file rather than fail. Directories are never replaced, and moving one does not allow this.</summary>
    public bool Overwrite { get; init; }

    /// <summary>
    /// Whether to copy and then delete when renaming is not possible, because the destination is on another volume or filesystem.
    /// Otherwise that fails with <see cref="FileSystemError.DifferentVolume"/>: with <see langword="false"/>, a move either
    /// happens at once or not at all.
    /// </summary>
    public bool AllowCopy { get; init; } = true;

    /// <summary>
    /// Who to tell about the progress, or <see langword="null"/>. Only a move that has to copy reports any. It is called from any
    /// thread, by the operation itself: whatever takes long in there slows down the move, and an exception stops it.
    /// <see cref="Progress{T}"/> has neither problem.
    /// </summary>
    public IProgress<CopyProgress>? Progress { get; init; }
}
