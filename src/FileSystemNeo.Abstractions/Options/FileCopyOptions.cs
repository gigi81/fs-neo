#pragma warning disable IDE0130 // The folder is only for tidiness, not part of the namespace.
// ReSharper disable once CheckNamespace
namespace FileSystemNeo.Abstractions;
#pragma warning restore IDE0130

/// <summary>How to copy a file. By default, fails if the destination exists.</summary>
public sealed record FileCopyOptions
{
    /// <summary>What to do if there is already a file at the destination.</summary>
    public ExistingFileAction IfExists { get; init; } = ExistingFileAction.Fail;

    /// <summary>
    /// Whether to make the copy under a temporary name in the directory of the destination, write it to the disk, and only then
    /// give it its name. Nobody can see an incomplete file at the destination, and whatever goes wrong, a file that was there
    /// before stays as it was.
    /// </summary>
    /// <remarks>
    /// The existing file is replaced by a new one, rather than written over: if the destination is a symbolic link, the link
    /// is replaced and its target does not change, and other hard links keep the old content. It takes the space for both files,
    /// and the permission to create files in the directory. If the process is killed, the temporary file, whose name ends with
    /// <c>.tmp</c>, can be left behind.
    /// </remarks>
    public bool Atomic { get; init; }

    /// <summary>
    /// Who to tell about the progress, or <see langword="null"/>. It is called from any thread, by the operation itself: whatever
    /// takes long in there slows down the copy, and an exception stops it. <see cref="Progress{T}"/> has neither problem.
    /// </summary>
    /// <remarks>
    /// How often depends on the filesystem, but always at the end. Copies that take no time, such as those in memory, are only
    /// reported then. Files that are skipped are not reported.
    /// </remarks>
    public IProgress<CopyProgress>? Progress { get; init; }

    /// <summary>Checks that the options make sense. To be called by whoever implements <see cref="IFile"/>.</summary>
    /// <exception cref="ArgumentException">They do not.</exception>
    public void Validate()
    {
        if (!Enum.IsDefined(IfExists))
        {
            throw new ArgumentOutOfRangeException(nameof(IfExists), IfExists, null);
        }
    }
}
