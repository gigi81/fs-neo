#pragma warning disable IDE0130 // The folder is only for tidiness, not part of the namespace.
// ReSharper disable once CheckNamespace
namespace FileSystemNeo.Abstractions;
#pragma warning restore IDE0130

/// <summary>The types of entries.</summary>
public enum FileSystemEntryType
{
    /// <summary>A regular file.</summary>
    File,

    /// <summary>A directory.</summary>
    Directory,

    /// <summary>A device, pipe, socket or other special file.</summary>
    Other,
}
