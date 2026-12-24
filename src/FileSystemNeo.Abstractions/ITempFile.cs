namespace FileSystemNeo.Abstractions;

/// <summary>A file that is deleted when this instance is disposed.</summary>
/// <remarks>
/// Disposing never fails, not even if the file is already gone or cannot be deleted. To keep the file, move it elsewhere.
/// </remarks>
public interface ITempFile : IFile, IAsyncDisposable;
