namespace FilesystemNeo.Abstractions;

/// <summary>An operation failed because of the state of the filesystem.</summary>
/// <remarks>Derives from <see cref="IOException"/> because that is what consumers of a <see cref="Stream"/> expect.</remarks>
public class FileSystemException : IOException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="error">The platform-independent reason.</param>
    /// <param name="message">The description of the error.</param>
    /// <param name="path">The path that caused the failure, when known.</param>
    /// <param name="nativeErrorCode">The <c>errno</c> or Win32 error code, or zero.</param>
    /// <param name="innerException">The cause, if it is another exception.</param>
    public FileSystemException(
        FileSystemError error, string message, string? path = null, int nativeErrorCode = 0, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
        Path = path;
        NativeErrorCode = nativeErrorCode;
    }

    /// <summary>The platform-independent reason.</summary>
    public FileSystemError Error { get; }

    /// <summary>The path that caused the failure, when known.</summary>
    public string? Path { get; }

    /// <summary>The <c>errno</c> or Win32 error code, or zero if the error does not come from the OS.</summary>
    public int NativeErrorCode { get; }
}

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

    /// <summary>The filesystem does not support the operation.</summary>
    NotSupported,
}
