namespace FileSystemNeo.Abstractions;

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
