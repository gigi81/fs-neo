#pragma warning disable IDE0130 // The folder is only for tidiness, not part of the namespace.
// ReSharper disable once CheckNamespace
namespace FileSystemNeo.Abstractions;
#pragma warning restore IDE0130

/// <summary>Platform-independent reasons for a failure.</summary>
public enum FileSystemError
{
    /// <summary>Anything else: see <see cref="FileSystemException.NativeErrorCode"/>.</summary>
    Unknown,

    /// <summary>The file or directory, or one that contains it, does not exist.</summary>
    NotFound,

    /// <summary>There is already something at the destination.</summary>
    AlreadyExists,

    /// <summary>The process does not have the necessary permissions.</summary>
    AccessDenied,

    /// <summary>A directory was expected but something else was found.</summary>
    NotADirectory,

    /// <summary>A file was expected but a directory was found.</summary>
    IsADirectory,

    /// <summary>The directory cannot be deleted because it is not empty.</summary>
    DirectoryNotEmpty,

    /// <summary>The file is in use, or the source and destination are the same file.</summary>
    InUse,

    /// <summary>The volume is full, or the quota of the user is exhausted.</summary>
    NoSpace,

    /// <summary>The volume is read-only.</summary>
    ReadOnly,

    /// <summary>The path, or one of its components, is not valid or is too long.</summary>
    InvalidPath,

    /// <summary>The source and destination are on different volumes.</summary>
    DifferentVolume,

    /// <summary>The destination is inside the directory to move or copy.</summary>
    InsideItself,

    /// <summary>The filesystem does not support the operation.</summary>
    NotSupported,
}
