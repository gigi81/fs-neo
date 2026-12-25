#pragma warning disable IDE0130 // The folder is only for tidiness, not part of the namespace.
// ReSharper disable once CheckNamespace
namespace FileSystemNeo.Abstractions;
#pragma warning restore IDE0130

/// <summary>What others can do with a file while it is open.</summary>
/// <remarks>
/// Only Windows tells all the values apart. Everywhere else, all of them except <see cref="None"/> are the same: they
/// allow whoever does not ask for <see cref="None"/>.
/// </remarks>
[Flags]
public enum FileSharing
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Open it for reading.</summary>
    Read = 1,

    /// <summary>Open it for writing.</summary>
    Write = 2,

    /// <summary>Open it for reading and writing.</summary>
    ReadWrite = Read | Write,

    /// <summary>Delete or move it. Unix always allows this.</summary>
    Delete = 4,
}
