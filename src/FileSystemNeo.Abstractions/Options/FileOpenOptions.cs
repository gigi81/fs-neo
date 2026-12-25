#pragma warning disable IDE0130 // The folder is only for tidiness, not part of the namespace.
// ReSharper disable once CheckNamespace
namespace FileSystemNeo.Abstractions;
#pragma warning restore IDE0130

/// <summary>How to open a file. By default, an existing one for reading.</summary>
public sealed record FileOpenOptions
{
    /// <summary>Whether to create the file, and what to do with its content.</summary>
    public FileOpenMode Mode { get; init; } = FileOpenMode.Open;

    /// <summary>What can be done with the file. Every mode that creates or discards something requires writing.</summary>
    public FileOpenAccess Access { get; init; } = FileOpenAccess.Read;

    /// <summary>What others can do with the file while it is open.</summary>
    public FileSharing Sharing { get; init; } = FileSharing.Read;

    /// <summary>
    /// The size of the buffer of the stream. With zero or one, every read or write reaches the filesystem. Otherwise the
    /// stream must be flushed or disposed for all the content to be written.
    /// </summary>
    public int BufferSize { get; init; }

    /// <summary>
    /// How much space to reserve for a new file, so that it cannot run out later. The length of the file is still zero.
    /// Only for <see cref="FileOpenMode.Create"/> and <see cref="FileOpenMode.CreateNew"/>.
    /// </summary>
    /// <remarks>Ignored where it is not supported.</remarks>
    public long PreallocationSize { get; init; }

    /// <summary>
    /// The permissions of the file if it gets created, further restricted by the settings of the process. Ignored on Windows.
    /// </summary>
    public UnixPermissions? CreatePermissions { get; init; }

    /// <summary>Checks that the options make sense together. To be called by whoever implements <see cref="IFile"/>.</summary>
    /// <exception cref="ArgumentException">They do not.</exception>
    public void Validate()
    {
        if (!Enum.IsDefined(Mode))
        {
            throw new ArgumentOutOfRangeException(nameof(Mode), Mode, null);
        }

        if (Access is < FileOpenAccess.Read or > FileOpenAccess.ReadWrite)
        {
            throw new ArgumentOutOfRangeException(nameof(Access), Access, null);
        }

        if ((Sharing & ~(FileSharing.ReadWrite | FileSharing.Delete)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(Sharing), Sharing, null);
        }

        ArgumentOutOfRangeException.ThrowIfNegative(BufferSize);
        ArgumentOutOfRangeException.ThrowIfNegative(PreallocationSize);
        if (Mode is not (FileOpenMode.Open or FileOpenMode.OpenOrCreate) && !Access.HasFlag(FileOpenAccess.Write))
        {
            throw new ArgumentException($"The mode {Mode} requires write access.", nameof(Access));
        }

        if (Mode == FileOpenMode.Append && Access != FileOpenAccess.Write)
        {
            throw new ArgumentException("A file opened for appending can only be written.", nameof(Access));
        }

        if (PreallocationSize > 0 && Mode is not (FileOpenMode.Create or FileOpenMode.CreateNew))
        {
            throw new ArgumentException("Space can only be reserved for new files.", nameof(PreallocationSize));
        }
    }
}
