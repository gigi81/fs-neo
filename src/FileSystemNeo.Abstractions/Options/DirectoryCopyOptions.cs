#pragma warning disable IDE0130 // The folder is only for tidiness, not part of the namespace.
// ReSharper disable once CheckNamespace
namespace FileSystemNeo.Abstractions;
#pragma warning restore IDE0130

/// <summary>How to copy a directory. By default, to a new or empty one, stopping at the first error.</summary>
public sealed record DirectoryCopyOptions
{
    /// <summary>What to do with the files that are already at the destination.</summary>
    /// <remarks>
    /// With <see cref="ExistingFileAction.Fail"/>, nothing is copied unless the destination is missing or empty. Any other value
    /// merges the two directories: what is only at the destination stays there. Symbolic links have no useful time, so
    /// <see cref="ExistingFileAction.OverwriteOlder"/> always replaces those that are in the way.
    /// </remarks>
    public ExistingFileAction IfExists { get; init; } = ExistingFileAction.Fail;

    /// <summary>What to do with the symbolic links inside the directory. If the directory itself is one, it is always followed.</summary>
    public LinkCopyMode Links { get; init; } = LinkCopyMode.Copy;

    /// <summary>
    /// Tells whether to copy an entry of the source, or <see langword="null"/> to copy everything. What is inside a directory that
    /// is left out is left out too.
    /// </summary>
    /// <remarks>With <see cref="MeasureFirst"/> it is called twice for each entry, and must give the same answer.</remarks>
    public Func<IFileSystemEntry, bool>? Filter { get; init; }

    /// <summary>
    /// Decides what to do when an entry of the source cannot be copied: <see langword="true"/> to go on without it, and
    /// <see langword="false"/> to stop, which throws the exception. If it is <see langword="null"/>, every error stops the copy.
    /// </summary>
    /// <remarks>
    /// It is not asked about the source and the destination themselves, nor about cancellation. When a directory cannot be listed
    /// or created, it is asked once, about the directory.
    /// </remarks>
    public Func<IFileSystemEntry, FileSystemException, bool>? OnError { get; init; }

    /// <summary>
    /// Who to tell about the progress, or <see langword="null"/>. It is called from any thread, by the operation itself: whatever
    /// takes long in there slows down the copy, and an exception stops it. <see cref="Progress{T}"/> has neither problem.
    /// </summary>
    public IProgress<CopyProgress>? Progress { get; init; }

    /// <summary>
    /// Whether to search the whole source before copying anything, so that <see cref="Progress"/> can tell the totals and
    /// <see cref="CopyProgress.Fraction"/>. That takes a while when there are many files. Without <see cref="Progress"/> it does nothing.
    /// </summary>
    public bool MeasureFirst { get; init; }

    /// <summary>Checks that the options make sense. To be called by whoever implements <see cref="IDirectory"/>.</summary>
    /// <exception cref="ArgumentException">They do not.</exception>
    public void Validate()
    {
        if (!Enum.IsDefined(IfExists))
        {
            throw new ArgumentOutOfRangeException(nameof(IfExists), IfExists, null);
        }

        if (!Enum.IsDefined(Links))
        {
            throw new ArgumentOutOfRangeException(nameof(Links), Links, null);
        }
    }
}
