#pragma warning disable IDE0130 // The folder is only for tidiness, not part of the namespace.
// ReSharper disable once CheckNamespace
namespace FileSystemNeo.Abstractions;
#pragma warning restore IDE0130

/// <summary>Attributes that come from Windows. The first two have an equivalent on Unix.</summary>
[Flags]
public enum FileSystemAttributes
{
    /// <summary>None of the others.</summary>
    None = 0,

    /// <summary>The file cannot be changed. On Unix, nobody has the permission to write.</summary>
    ReadOnly = 0x1,

    /// <summary>
    /// The entry is normally not shown. On Unix this is the case when the name starts with a dot; macOS also has an
    /// attribute like the one of Windows, that can be changed.
    /// </summary>
    Hidden = 0x2,

    /// <summary>The entry belongs to the OS. Only on Windows.</summary>
    System = 0x4,

    /// <summary>The entry was changed after its last backup. Only on Windows.</summary>
    Archive = 0x20,
}
