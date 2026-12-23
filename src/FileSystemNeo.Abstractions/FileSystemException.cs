namespace FileSystemNeo.Abstractions;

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
