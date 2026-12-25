#pragma warning disable IDE0130 // The folder is only for tidiness, not part of the namespace.
// ReSharper disable once CheckNamespace
namespace FileSystemNeo.Abstractions;
#pragma warning restore IDE0130

/// <summary>What to look for when listing a directory. By default, everything directly inside it.</summary>
public sealed record ListOptions
{
    /// <summary>
    /// The names to include, where <c>*</c> stands for any text, even empty, and <c>?</c> for exactly one character.
    /// As in .NET, <c>*.*</c> includes the names without a dot too.
    /// </summary>
    /// <remarks>It only selects what is returned: subdirectories are searched whatever their name.</remarks>
    public string Pattern { get; init; } = "*";

    /// <summary>
    /// Whether the case matters in <see cref="Pattern"/>, or <see langword="null"/> to do the same as the filesystem.
    /// </summary>
    public bool? CaseSensitive { get; init; }

    /// <summary>Whether to list the content of the subdirectories too, whatever their depth.</summary>
    public bool Recursive { get; init; }

    /// <summary>
    /// How many levels of subdirectories to enter if <see cref="Recursive"/> is set. Zero is the same as not setting it.
    /// </summary>
    public int MaxDepth { get; init; } = int.MaxValue;

    /// <summary>
    /// Whether to enter the subdirectories that are symbolic links. A link to a directory that contains it is returned
    /// but never entered, so that the listing always ends.
    /// </summary>
    public bool FollowLinks { get; init; } = true;

    /// <summary>Whether to skip what the process is not allowed to access, rather than fail.</summary>
    public bool IgnoreInaccessible { get; init; }
}
