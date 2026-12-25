#pragma warning disable IDE0130 // The folder is only for tidiness, not part of the namespace.
// ReSharper disable once CheckNamespace
namespace FileSystemNeo.Abstractions;
#pragma warning restore IDE0130

/// <summary>What copying a directory does with the symbolic links inside it.</summary>
public enum LinkCopyMode
{
    /// <summary>
    /// Creates a link with the same target, exactly as it is written in the original. A relative one that leads outside of the
    /// directory may lead nowhere, or elsewhere, from the new place.
    /// </summary>
    Copy,

    /// <summary>Copies what the links lead to, as if it were there. Those that lead nowhere are an error.</summary>
    Follow,

    /// <summary>Leaves them out.</summary>
    Skip,
}
