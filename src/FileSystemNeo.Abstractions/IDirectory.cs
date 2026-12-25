namespace FileSystemNeo.Abstractions;

/// <summary>A reference to a directory, which may or may not exist.</summary>
/// <remarks>
/// <para>
/// <b>Failures:</b> besides the ones listed for each method, any of them can fail with <see cref="FileSystemError.AccessDenied"/>,
/// <see cref="FileSystemError.InvalidPath"/>, or <see cref="FileSystemError.Unknown"/> for things such as a broken disk. Those that
/// change something can also fail with <see cref="FileSystemError.ReadOnly"/> and <see cref="FileSystemError.NoSpace"/>.
/// </para>
/// <para>
/// The guarantees of each operation, and the differences between the systems, are described in
/// <see href="https://github.com/gigi81/fs-neo/blob/main/docs/BEHAVIOR.md">docs/BEHAVIOR.md</see>.
/// </para>
/// </remarks>
public interface IDirectory : IFileSystemEntry
{
    /// <summary>Gets a reference to a file inside this directory.</summary>
    /// <param name="path">
    /// A name, or several separated by <c>/</c> (or <c>\</c> on Windows). It cannot lead outside of this directory: absolute
    /// paths, <c>.</c> and <c>..</c> are rejected.
    /// </param>
    /// <exception cref="ArgumentException">The path is not valid.</exception>
    IFile File(string path);

    /// <summary>Gets a reference to a directory inside this directory.</summary>
    /// <param name="path"><inheritdoc cref="File" path="/param[@name='path']/node()"/></param>
    /// <exception cref="ArgumentException">The path is not valid.</exception>
    IDirectory SubDirectory(string path);

    /// <summary>Gets the path that leads from this directory to an entry of the same filesystem.</summary>
    /// <returns>
    /// A path that can start with <c>..</c>, or <c>.</c> for this directory itself. If the entry is on another root, its
    /// absolute path.
    /// </returns>
    /// <remarks>Only looks at the paths, not at the filesystem.</remarks>
    string GetRelativePath(IFileSystemEntry entry);

    /// <summary>Creates the directory and any missing parent. Does nothing if it already exists.</summary>
    /// <remarks>
    /// Many can do it at the same time, and all of them succeed: it does not tell who created it. If it fails, some of the parents
    /// may have been created. On Unix the usual permissions apply, restricted by the settings of the process.
    /// </remarks>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.AlreadyExists"/>: there is a file. <see cref="FileSystemError.NotADirectory"/> or, on Windows,
    /// <see cref="FileSystemError.NotFound"/>: one of the parents is a file.
    /// </exception>
    Task Create(CancellationToken cancellationToken = default);

    /// <summary>Deletes the directory. Does nothing if it does not exist, but fails if its parent does not.</summary>
    /// <param name="recursive">
    /// Whether to delete the content too. Otherwise the directory must be empty. Symbolic links are deleted, never followed.
    /// </param>
    /// <param name="cancellationToken">Cancels the operation. What was already deleted is not restored.</param>
    /// <remarks>
    /// Deleting the content is not atomic: it is done one entry at a time, and stops at the first error with some of it already
    /// gone. If others create something in the meantime, it fails with <see cref="FileSystemError.DirectoryNotEmpty"/>. On Unix,
    /// nobody can make it delete anything elsewhere by replacing a directory with a link while it runs. There is no recycle bin.
    /// </remarks>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/>: the parent does not exist. <see cref="FileSystemError.NotADirectory"/>: it is a file.
    /// <see cref="FileSystemError.DirectoryNotEmpty"/>: it is not empty. <see cref="FileSystemError.InUse"/> or
    /// <see cref="FileSystemError.AccessDenied"/>: something in it cannot be deleted, on Windows also because it is open or has the
    /// attribute <see cref="FileSystemAttributes.ReadOnly"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">The directory is a root.</exception>
    Task Delete(bool recursive = false, CancellationToken cancellationToken = default);

    /// <summary>Copies this directory, with everything it contains, to <paramref name="destination"/>.</summary>
    /// <param name="destination">
    /// Where the content goes: not the directory that is going to contain the copy, but the copy itself. It is created if needed,
    /// with its parents. It can belong to a different <see cref="IFileSystem"/>.
    /// </param>
    /// <param name="options">
    /// What to do with existing files, links and errors, what to leave out, and who to tell about the progress. If it is
    /// <see langword="null"/>, everything is copied to a new or empty directory.
    /// </param>
    /// <param name="cancellationToken">Cancels the operation, with the same consequences as a failure.</param>
    /// <remarks>
    /// <para>
    /// <b>Not atomic:</b> the files are copied one at a time, and others can see an incomplete directory in the meantime. If it
    /// fails, or is cancelled, <b>what was already copied stays</b>, but no incomplete file does, except one that was being
    /// overwritten: see <see cref="IFile.CopyTo(IFile, FileCopyOptions, CancellationToken)"/>. To continue later, use
    /// <see cref="ExistingFileAction.Skip"/>. For a destination that appears all at once, copy to a temporary directory next to it,
    /// and then move that.
    /// </para>
    /// <para>
    /// <b>What is copied:</b> for files, the same as when copying them one by one. For new directories the times and, within the same
    /// filesystem, the permissions and attributes. The directories that were already there keep their own. Special files, such as
    /// pipes and devices, are an error.
    /// </para>
    /// <para>
    /// The names in each directory are read before copying what is in it, so what others change in the meantime may or may not be
    /// copied. Links already present inside the destination are never followed: they are replaced if files are, or are an error.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The options are not valid.</exception>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/> or <see cref="FileSystemError.NotADirectory"/>: there is no directory to copy.
    /// <see cref="FileSystemError.AlreadyExists"/>: the destination is not empty and nothing says what to do about it, or a file is
    /// where a directory should go or the opposite. <see cref="FileSystemError.InsideItself"/>: the destination is inside this
    /// directory. <see cref="FileSystemError.InUse"/>: it is this directory, or a file is open in a way that is not compatible.
    /// <see cref="FileSystemError.NotSupported"/>: there is a special file.
    /// </exception>
    Task CopyTo(IDirectory destination, DirectoryCopyOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>Moves or renames this directory to <paramref name="destination"/>, wherever it is.</summary>
    /// <param name="destination"><inheritdoc cref="MoveTo(IDirectory, MoveOptions, CancellationToken)" path="/param[@name='destination']/node()"/></param>
    /// <param name="cancellationToken"><inheritdoc cref="MoveTo(IDirectory, MoveOptions, CancellationToken)" path="/param[@name='cancellationToken']/node()"/></param>
    /// <remarks><inheritdoc cref="MoveTo(IDirectory, MoveOptions, CancellationToken)" path="/remarks/node()"/></remarks>
    /// <exception cref="InvalidOperationException">The directory is a root.</exception>
    /// <exception cref="FileSystemException"><inheritdoc cref="MoveTo(IDirectory, MoveOptions, CancellationToken)" path="/exception[@cref='T:FileSystemNeo.Abstractions.FileSystemException']/node()"/></exception>
    Task MoveTo(IDirectory destination, CancellationToken cancellationToken = default);

    /// <summary>Moves or renames this directory to <paramref name="destination"/>.</summary>
    /// <param name="destination">
    /// The new location: not the directory that is going to contain this one, but its new path. Its parent must exist, and there must
    /// be nothing there, not even an empty directory. If it is the current path, nothing happens. It can belong to a different <see cref="IFileSystem"/>. This instance keeps
    /// referring to the old location.
    /// </param>
    /// <param name="options">Whether to copy if needed, and who to tell about the progress.</param>
    /// <param name="cancellationToken">Cancels the operation, as long as everything is still here.</param>
    /// <remarks>
    /// <para>
    /// <b>Within a volume</b> the directory is renamed, which takes no time and is atomic, whatever it contains.
    /// </para>
    /// <para>
    /// <b>To another volume or filesystem</b> everything is copied to a temporary directory next to the destination, written to the
    /// disk and renamed, and only then deleted from here. So the destination appears complete and all at once, and nothing is
    /// deleted before that. If the deletion fails, which is reported as an error, the destination is complete and what could not be
    /// deleted is still here. What others change in here in the meantime can be lost, and only what
    /// <see cref="CopyTo(IDirectory, DirectoryCopyOptions, CancellationToken)"/> copies is kept. If the process is killed, the
    /// temporary directory, whose name ends with <c>.tmp</c>, can be left behind. To do without all this, see
    /// <see cref="MoveOptions.AllowCopy"/>.
    /// </para>
    /// <para>
    /// A symbolic link is moved as such, without changing where it leads. On the few filesystems of Unix that cannot rename without
    /// replacing, an empty directory that somebody creates at the destination at that very moment is replaced.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException"><see cref="MoveOptions.Overwrite"/> is set.</exception>
    /// <exception cref="InvalidOperationException">The directory is a root.</exception>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/>: this directory, or the one to contain the destination, does not exist.
    /// <see cref="FileSystemError.NotADirectory"/>: this is a file. <see cref="FileSystemError.AlreadyExists"/>: there is something at
    /// the destination. <see cref="FileSystemError.InsideItself"/>: the destination is inside this directory.
    /// <see cref="FileSystemError.DifferentVolume"/>: only without <see cref="MoveOptions.AllowCopy"/>.
    /// <see cref="FileSystemError.AccessDenied"/> or <see cref="FileSystemError.InUse"/>: on Windows, also when anything in it is open.
    /// </exception>
    Task MoveTo(IDirectory destination, MoveOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the total size in bytes of the files in this directory and all its descendants, without following symbolic links.
    /// </summary>
    /// <remarks>
    /// Not a snapshot: files that change in the meantime may or may not be counted. Fails if any subdirectory cannot be listed. The
    /// space on the disk can be different: files with several hard links are counted once for each of them.
    /// </remarks>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/> or <see cref="FileSystemError.NotADirectory"/>: there is no such directory.
    /// </exception>
    ValueTask<long> Size(CancellationToken cancellationToken = default);

    /// <summary>Lists the files directly inside this directory, in no particular order.</summary>
    /// <remarks>
    /// Everything that is not a directory is considered a file, dangling symbolic links included.
    /// Changes made to the directory while it is being enumerated may or may not be seen. Entries are read in groups, so what is
    /// returned may be gone already: be ready for <see cref="FileSystemError.NotFound"/>. If the directory does not exist, or cannot be
    /// listed, the enumeration fails, not this call. A subdirectory that disappears during a recursive listing is skipped.
    /// </remarks>
    IAsyncEnumerable<IFile> GetFiles(CancellationToken cancellationToken = default);

    /// <summary>Lists the directories, and symbolic links to directories, directly inside this directory.</summary>
    /// <remarks><inheritdoc cref="GetFiles(CancellationToken)" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<IDirectory> GetDirectories(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists everything directly inside this directory. Each item is either an <see cref="IFile"/> or an <see cref="IDirectory"/>.
    /// </summary>
    /// <remarks><inheritdoc cref="GetFiles(CancellationToken)" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<IFileSystemEntry> GetEntries(CancellationToken cancellationToken = default);

    /// <summary>Lists some of the files in this directory and, if asked, in its subdirectories.</summary>
    /// <remarks><inheritdoc cref="GetFiles(CancellationToken)" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<IFile> GetFiles(ListOptions options, CancellationToken cancellationToken = default);

    /// <summary>Lists some of the directories, and symbolic links to directories, in this directory and, if asked, in its subdirectories.</summary>
    /// <remarks><inheritdoc cref="GetFiles(CancellationToken)" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<IDirectory> GetDirectories(ListOptions options, CancellationToken cancellationToken = default);

    /// <summary>Lists some of the entries in this directory and, if asked, in its subdirectories.</summary>
    /// <remarks><inheritdoc cref="GetFiles(CancellationToken)" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<IFileSystemEntry> GetEntries(ListOptions options, CancellationToken cancellationToken = default);

    /// <summary>Lists entries along with their metadata. Faster than getting it for each of them later.</summary>
    /// <param name="options">What to list, or <see langword="null"/> for everything directly inside this directory.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <remarks><inheritdoc cref="GetFiles(CancellationToken)" path="/remarks/node()"/></remarks>
    IAsyncEnumerable<FileSystemEntryWithInfo> GetEntriesWithInfo(
        ListOptions? options = null, CancellationToken cancellationToken = default);
}
