namespace FileSystemNeo.Abstractions;

/// <summary>A directory that is deleted with all its content when this instance is disposed.</summary>
/// <remarks>
/// Disposing never fails, not even if the directory is already gone or some of it cannot be deleted. To keep the
/// directory, move it elsewhere.
/// </remarks>
public interface ITempDirectory : IDirectory, IAsyncDisposable;
