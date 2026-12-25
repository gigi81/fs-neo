#pragma warning disable IDE0130 // The folder is only for tidiness, not part of the namespace.
// ReSharper disable once CheckNamespace
namespace FileSystemNeo.Abstractions;
#pragma warning restore IDE0130

/// <summary>What to do when opening a file, depending on whether it exists.</summary>
public enum FileOpenMode
{
    /// <summary>Opens an existing file, or fails.</summary>
    Open,

    /// <summary>Opens the file, creating it if needed.</summary>
    OpenOrCreate,

    /// <summary>Creates the file, or fails if it exists. The check and the creation are a single operation.</summary>
    CreateNew,

    /// <summary>Creates the file, discarding the content of an existing one.</summary>
    Create,

    /// <summary>Opens an existing file and discards its content, or fails.</summary>
    Truncate,

    /// <summary>Opens the file, creating it if needed, so that everything is written at its end. The stream is not seekable.</summary>
    Append,
}
