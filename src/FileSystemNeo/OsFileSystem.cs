using System.Runtime.InteropServices;
using FileSystemNeo.Abstractions;

namespace FileSystemNeo;

/// <summary>What the filesystems that call the OS have in common.</summary>
public abstract class OsFileSystem : BaseFileSystem
{
    private protected OsFileSystem()
    {
    }

    // All the instances give access to the same files.
    internal override bool HasSameFilesAs(BaseFileSystem other) => other is OsFileSystem;

    /// <summary>Creates a single directory.</summary>
    /// <returns>Zero or the native error code.</returns>
    private protected abstract int MakeDirectory(string path, UnixPermissions? permissions = null);

    private protected abstract FileSystemError MapError(int nativeError);

    internal override void CreateNewDirectory(string path, UnixPermissions? permissions)
    {
        var error = MakeDirectory(path, permissions);
        if (error != 0)
        {
            throw NativeError(error, path);
        }
    }

    internal override void CreateDirectory(string path)
    {
        var error = MakeDirectory(path);
        if (error == 0)
        {
            return;
        }

        if (MapError(error) == FileSystemError.NotFound && GetParentPath(path) is { } parent)
        {
            CreateDirectory(parent);
            error = MakeDirectory(path);
            if (error == 0)
            {
                return;
            }
        }

        // Rather than relying on the error code: an existing directory can also be reported as read-only, for example.
        if (!IsDirectory(path))
        {
            throw NativeError(error, path);
        }
    }

    internal FileSystemException NativeError(int nativeError, string path) =>
        new(MapError(nativeError), $"{Marshal.GetPInvokeErrorMessage(nativeError)}: '{path}'.", path, nativeError);
}
