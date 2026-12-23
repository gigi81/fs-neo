using FilesystemNeo.Native;

namespace FilesystemNeo.Virtual;

/// <summary>A file or directory of a <see cref="VirtualFilesystem"/>.</summary>
/// <param name="lowerPath">Where to find in the lower filesystem whatever is not in memory, or <see langword="null"/>.</param>
internal abstract class VirtualNode(string? lowerPath)
{
    public abstract EntryKind Kind { get; }

    public string? LowerPath { get; } = lowerPath;

    /// <summary>
    /// Whether the node is part of the tree. Otherwise it was only created to describe something of the lower filesystem
    /// that has no changes, and is to be forgotten after use.
    /// </summary>
    public bool IsAttached { get; set; }

    /// <summary>The creation time, or <see langword="null"/> to use the one of the lower filesystem.</summary>
    public DateTimeOffset? Created { get; set; }

    /// <summary>The time of the last change, or <see langword="null"/> to use the one of the lower filesystem.</summary>
    public DateTimeOffset? Modified { get; set; }
}
