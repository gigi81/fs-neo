using FilesystemNeo.Abstractions;

namespace FilesystemNeo.Virtual;

/// <summary>Where a path leads to.</summary>
/// <param name="Directories">The directories from the root to the one that contains the entry.</param>
/// <param name="Name">The name of the entry, or <see langword="null"/> if it is the last of the directories itself.</param>
/// <param name="Node">The entry, or <see langword="null"/> if there is none.</param>
internal sealed record VirtualLocation(
    IReadOnlyList<(string Name, VirtualDirectory Node)> Directories, string? Name, VirtualNode? Node)
{
    /// <summary>Why the containing directory could not be reached, if that is the case.</summary>
    public FileSystemError? Failure { get; private init; }

    public VirtualDirectory Parent => Directories[^1].Node;

    public static VirtualLocation Unreachable(FileSystemError error) => new([], null, null) { Failure = error };
}
