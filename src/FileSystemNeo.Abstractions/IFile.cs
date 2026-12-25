namespace FileSystemNeo.Abstractions;

/// <summary>A reference to a file, which may or may not exist.</summary>
/// <remarks>
/// <para>
/// <b>Symbolic links:</b> opening and copying follow them. Deleting and moving act on the link itself.
/// </para>
/// <para>
/// <b>Locks:</b> files are locked while they are open: they can be opened several times for reading and, on Unix only, appending,
/// but only once in any other way, unless <see cref="FileOpenOptions.Sharing"/> says otherwise. Whoever breaks the rule gets
/// <see cref="FileSystemError.InUse"/>. On Unix the locks are advisory: they are seen by .NET programs, but not by most others, and
/// they do not prevent deleting, moving or replacing the file.
/// </para>
/// <para>
/// <b>Streams:</b> unless a buffer is asked for, they are unbuffered, so every read or write reaches the OS. They support one
/// operation at a time. The OS keeps what is written in memory for a while: after a power failure it can be lost, even if the
/// stream was flushed and disposed. Only <see cref="IRandomAccessFile.Flush"/> and the operations that say so wait for the disk.
/// </para>
/// <para>
/// <b>Failures:</b> besides the ones listed for each method, any of them can fail with <see cref="FileSystemError.AccessDenied"/>,
/// <see cref="FileSystemError.InvalidPath"/>, or <see cref="FileSystemError.Unknown"/> for things such as a broken disk. Those that
/// change something can also fail with <see cref="FileSystemError.ReadOnly"/>, and those that write with
/// <see cref="FileSystemError.NoSpace"/>.
/// </para>
/// <para>
/// The guarantees of each operation, and the differences between the systems, are described in
/// <see href="https://github.com/gigi81/fs-neo/blob/main/docs/BEHAVIOR.md">docs/BEHAVIOR.md</see>.
/// </para>
/// </remarks>
public interface IFile : IFileSystemEntry
{
    /// <summary>
    /// The part of the name from the last dot, included, or an empty string if there is none or nothing follows it.
    /// </summary>
    string Extension { get; }

    /// <summary>The part of the name before the last dot, or the whole name if there is none.</summary>
    string NameWithoutExtension { get; }

    /// <summary>Opens the file in any of the supported ways. The other methods are shortcuts for the most common ones.</summary>
    /// <param name="options">How to open it. See <see cref="FileOpenMode"/> for what happens to an existing file.</param>
    /// <param name="cancellationToken">Cancels the operation. The file may have been created already.</param>
    /// <returns>The stream. The file stays open, and locked, until it is disposed.</returns>
    /// <remarks>
    /// With <see cref="FileOpenMode.Create"/> or <see cref="FileOpenMode.Truncate"/>, the old content is gone as soon as this
    /// completes, before anything new is written. To replace a file without that risk, see
    /// <see cref="FileContentExtensions.WriteAllBytesAtomic"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The options do not make sense together.</exception>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/>: the file does not exist and the mode does not create it, or its directory does not
    /// exist. <see cref="FileSystemError.AlreadyExists"/>: only with <see cref="FileOpenMode.CreateNew"/>.
    /// <see cref="FileSystemError.InUse"/>: somebody has it open in a way that is not compatible.
    /// <see cref="FileSystemError.IsADirectory"/>: there is a directory.
    /// </exception>
    Task<Stream> Open(FileOpenOptions options, CancellationToken cancellationToken = default);

    /// <summary>Opens the file in order to read or write at any offset, even many times in parallel.</summary>
    /// <param name="options">
    /// How to open it, or <see langword="null"/> to read an existing file. Appending is not possible, and there is no buffer.
    /// </param>
    /// <param name="cancellationToken">Cancels the operation. The file may have been created already.</param>
    /// <exception cref="ArgumentException">The options do not make sense together.</exception>
    /// <exception cref="FileSystemException">
    /// The same as <see cref="Open"/>, or <see cref="FileSystemError.NotSupported"/> for the special files that have no offsets.
    /// </exception>
    Task<IRandomAccessFile> OpenRandomAccess(FileOpenOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>Opens an existing file for reading. Others can open it for reading too, but not for writing.</summary>
    /// <exception cref="FileSystemException"><inheritdoc cref="Open" path="/exception[@cref='T:FileSystemNeo.Abstractions.FileSystemException']/node()"/></exception>
    Task<Stream> OpenRead(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the file for writing from its beginning, creating it if needed. Nobody else can open it until the stream is disposed.
    /// </summary>
    /// <remarks>
    /// Existing content is kept until it is written over, so writing less than there was leaves the rest of the old content at the
    /// end. To discard it, use <see cref="FileOpenMode.Create"/> with <see cref="Open"/>.
    /// </remarks>
    /// <exception cref="FileSystemException"><inheritdoc cref="Open" path="/exception[@cref='T:FileSystemNeo.Abstractions.FileSystemException']/node()"/></exception>
    Task<Stream> OpenWrite(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the file for writing at its end, creating it if needed. The stream is not seekable. Others can read or append at the same
    /// time on Unix, while on Windows everybody has to ask for <see cref="FileSharing.ReadWrite"/>.
    /// </summary>
    /// <remarks>
    /// Every write goes to the end that the file has at that moment, and no two writes end up in the same place. This does not
    /// hold on network filesystems, and a write that the OS splits, because it is huge or the disk is nearly full, can have
    /// something else in the middle.
    /// </remarks>
    /// <exception cref="FileSystemException"><inheritdoc cref="Open" path="/exception[@cref='T:FileSystemNeo.Abstractions.FileSystemException']/node()"/></exception>
    Task<Stream> OpenAppend(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the file for reading and writing from its beginning, keeping its content and creating it if needed. Nobody else can
    /// open it until the stream is disposed.
    /// </summary>
    /// <exception cref="FileSystemException"><inheritdoc cref="Open" path="/exception[@cref='T:FileSystemNeo.Abstractions.FileSystemException']/node()"/></exception>
    Task<Stream> OpenReadWrite(CancellationToken cancellationToken = default);

    /// <summary>Creates an empty file. Its directory must exist.</summary>
    /// <param name="overwrite">
    /// Whether to discard the content of an existing file rather than fail. If not, the check and the creation are a single
    /// operation: of several callers, only one succeeds.
    /// </param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/>: the directory does not exist. <see cref="FileSystemError.AlreadyExists"/>: only
    /// without <paramref name="overwrite"/>. <see cref="FileSystemError.InUse"/>: somebody has the existing file open.
    /// <see cref="FileSystemError.IsADirectory"/>: there is a directory.
    /// </exception>
    Task Create(bool overwrite = true, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the file. Does nothing if it does not exist, but fails if its directory does not. Deleting a symbolic link leaves its
    /// target alone.
    /// </summary>
    /// <remarks>
    /// The file disappears at once. On Unix, those who have it open can go on using it, and its space is only freed when they are
    /// done. On Windows, that makes this fail, unless they allowed it with <see cref="FileSharing.Delete"/>. There is no recycle bin.
    /// </remarks>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/>: the directory that should contain the file does not exist.
    /// <see cref="FileSystemError.IsADirectory"/>: there is a directory. <see cref="FileSystemError.InUse"/>: somebody has it open,
    /// only on Windows. <see cref="FileSystemError.AccessDenied"/>: on Windows, also when the file has the attribute
    /// <see cref="FileSystemAttributes.ReadOnly"/>; on Unix what matters is the permission to write in the directory.
    /// </exception>
    Task Delete(CancellationToken cancellationToken = default);

    /// <summary>Copies this file to <paramref name="destination"/>, failing or writing over it if it exists.</summary>
    /// <param name="destination">The file to create. Its directory must exist. It can belong to a different <see cref="IFileSystem"/>.</param>
    /// <param name="overwrite">Whether to replace the content of an existing file rather than fail.</param>
    /// <param name="cancellationToken"><inheritdoc cref="CopyTo(IFile, FileCopyOptions, CancellationToken)" path="/param[@name='cancellationToken']/node()"/></param>
    /// <remarks><inheritdoc cref="CopyTo(IFile, FileCopyOptions, CancellationToken)" path="/remarks/node()"/></remarks>
    /// <exception cref="FileSystemException"><inheritdoc cref="CopyTo(IFile, FileCopyOptions, CancellationToken)" path="/exception/node()"/></exception>
    Task CopyTo(IFile destination, bool overwrite = false, CancellationToken cancellationToken = default);

    /// <summary>Copies this file to <paramref name="destination"/>.</summary>
    /// <param name="destination">The file to create. Its directory must exist. It can belong to a different <see cref="IFileSystem"/>.</param>
    /// <param name="options">What to do if the destination exists, whether to replace it at once, and who to tell about the progress.</param>
    /// <param name="cancellationToken">Cancels the operation, with the same consequences as a failure.</param>
    /// <remarks>
    /// <para>
    /// <b>What is copied:</b> the content, and the times of the last change and access. Within the same filesystem, also the
    /// permissions on Unix (but not those to run as somebody else), and the attributes and alternate streams on Windows. Not the
    /// owner, the access control lists or the extended attributes. Links are followed: the copy is always a file.
    /// </para>
    /// <para>
    /// <b>Not atomic</b>, unless <see cref="FileCopyOptions.Atomic"/> is set. While it runs, others can see an incomplete file at the
    /// destination. If it fails, a file that it created is deleted. A file that was already there is written over in place, so
    /// <b>its old content is lost as soon as the copy begins</b>: after a failure it is incomplete or, on Windows, gone.
    /// </para>
    /// <para>
    /// If the source changes during the copy, the result can be a mix. .NET programs are kept from writing to it, others are not on
    /// Unix.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The options are not valid.</exception>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/>: this file, or the directory of the destination, does not exist.
    /// <see cref="FileSystemError.AlreadyExists"/>: there is something at the destination, and it was not to be replaced.
    /// <see cref="FileSystemError.InUse"/>: either file is open in a way that is not compatible, or they are the same file.
    /// <see cref="FileSystemError.IsADirectory"/>: this, or the destination, is a directory.
    /// </exception>
    Task CopyTo(IFile destination, FileCopyOptions options, CancellationToken cancellationToken = default);

    /// <summary>Moves or renames this file to <paramref name="destination"/>, wherever it is.</summary>
    /// <param name="destination"><inheritdoc cref="MoveTo(IFile, MoveOptions, CancellationToken)" path="/param[@name='destination']/node()"/></param>
    /// <param name="overwrite">Whether to replace an existing file rather than fail.</param>
    /// <param name="cancellationToken"><inheritdoc cref="MoveTo(IFile, MoveOptions, CancellationToken)" path="/param[@name='cancellationToken']/node()"/></param>
    /// <remarks><inheritdoc cref="MoveTo(IFile, MoveOptions, CancellationToken)" path="/remarks/node()"/></remarks>
    /// <exception cref="FileSystemException"><inheritdoc cref="MoveTo(IFile, MoveOptions, CancellationToken)" path="/exception/node()"/></exception>
    Task MoveTo(IFile destination, bool overwrite = false, CancellationToken cancellationToken = default);

    /// <summary>Moves or renames this file to <paramref name="destination"/>.</summary>
    /// <param name="destination">
    /// The new location. Its directory must exist. It can belong to a different <see cref="IFileSystem"/>. This instance keeps
    /// referring to the old location.
    /// </param>
    /// <param name="options">Whether to replace an existing file, whether to copy if needed, and who to tell about the progress.</param>
    /// <param name="cancellationToken">Cancels the operation, as long as the file is still here.</param>
    /// <remarks>
    /// <para>
    /// <b>Within a volume</b> the file is renamed, which takes no time and is atomic: at any moment others see it either here or
    /// there, and an existing file is replaced at once. Nothing about the file changes.
    /// </para>
    /// <para>
    /// <b>To another volume or filesystem</b> the file is copied to a temporary name next to the destination, written to the disk,
    /// renamed, and only then deleted from here. So the destination is never incomplete, an existing file stays as it was until it
    /// is replaced at once, and a failure or a power cut can never lose the content. What it can do is leave the file in both
    /// places: this happens if it cannot be deleted from here, which is reported as an error. What others write to the file in the
    /// meantime can be lost, and only what <see cref="CopyTo(IFile, FileCopyOptions, CancellationToken)"/> copies is kept. To do
    /// without all this, see <see cref="MoveOptions.AllowCopy"/>.
    /// </para>
    /// <para>
    /// Moving a file to itself does nothing. A symbolic link is moved as such, without changing where it leads. Not replacing an
    /// existing file is guaranteed even if it is created during the move, by the OS or, on the few filesystems of Unix that cannot
    /// do it, by creating an empty file at the destination first, that others can see for an instant.
    /// </para>
    /// </remarks>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/>: this file, or the directory of the destination, does not exist.
    /// <see cref="FileSystemError.AlreadyExists"/>: there is something at the destination, and it was not to be replaced.
    /// <see cref="FileSystemError.IsADirectory"/>: this, or the destination, is a directory.
    /// <see cref="FileSystemError.InUse"/>: somebody has either file open. Within a volume this only happens on Windows.
    /// <see cref="FileSystemError.DifferentVolume"/>: only without <see cref="MoveOptions.AllowCopy"/>, or for special files.
    /// </exception>
    Task MoveTo(IFile destination, MoveOptions options, CancellationToken cancellationToken = default);

    /// <summary>Gets the size in bytes, following symbolic links.</summary>
    /// <remarks>On Windows, it can be behind what is being written through a stream that is still open.</remarks>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/> or <see cref="FileSystemError.IsADirectory"/>: there is no such file.
    /// </exception>
    ValueTask<long> Size(CancellationToken cancellationToken = default);
}
