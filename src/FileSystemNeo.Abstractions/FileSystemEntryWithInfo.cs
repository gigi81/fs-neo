namespace FileSystemNeo.Abstractions;

/// <summary>An entry found in a directory, along with its metadata at that time.</summary>
/// <param name="Entry">Either an <see cref="IFile"/> or an <see cref="IDirectory"/>.</param>
/// <param name="Info">
/// The metadata, following symbolic links. For a link that leads nowhere, it describes the link itself.
/// </param>
public readonly record struct FileSystemEntryWithInfo(IFileSystemEntry Entry, FileSystemEntryInfo Info);
