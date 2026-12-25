namespace FileSystemNeo.Abstractions;

/// <summary>Common operations on directories, made of the ones of <see cref="IDirectory"/>.</summary>
public static class DirectoryExtensions
{
    /// <summary>Checks that there is nothing in a directory, reading no more of it than needed.</summary>
    /// <param name="directory">The directory.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/> or <see cref="FileSystemError.NotADirectory"/>: a directory that does not exist is not
    /// an empty one. <see cref="FileSystemError.AccessDenied"/>: it cannot be listed.
    /// </exception>
    public static async Task<bool> IsEmpty(this IDirectory directory, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(directory);
        await foreach (var unused in directory.GetEntries(cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        return true;
    }

    /// <summary>Deletes everything inside a directory, but not the directory itself, which keeps its permissions and identity.</summary>
    /// <param name="directory">The directory. If it is a symbolic link, the content of its target is deleted.</param>
    /// <param name="cancellationToken">Cancels the operation. What was already deleted is not restored.</param>
    /// <remarks>
    /// Not atomic: it stops at the first error, leaving the rest. Symbolic links inside the directory are deleted, never followed.
    /// What others create in the meantime may survive.
    /// </remarks>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/> or <see cref="FileSystemError.NotADirectory"/>: there is no such directory.
    /// <see cref="FileSystemError.AccessDenied"/> or <see cref="FileSystemError.InUse"/>: something in it cannot be deleted.
    /// </exception>
    public static async Task DeleteContent(this IDirectory directory, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(directory);

        // Deleting while enumerating can make some filesystems skip entries.
        var entries = new List<IFileSystemEntry>();
        await foreach (var entry in directory.GetEntries(cancellationToken).ConfigureAwait(false))
        {
            entries.Add(entry);
        }

        foreach (var entry in entries)
        {
            try
            {
                await (entry is IDirectory child
                    ? child.Delete(recursive: true, cancellationToken)
                    : ((IFile)entry).Delete(cancellationToken)).ConfigureAwait(false);
            }
            catch (FileSystemException e) when (e.Error == FileSystemError.NotFound)
            {
                // Somebody else did it.
            }
        }
    }
}
