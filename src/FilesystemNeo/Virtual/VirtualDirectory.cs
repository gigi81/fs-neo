using FilesystemNeo.Native;

namespace FilesystemNeo.Virtual;

internal sealed class VirtualDirectory(string? lowerPath, StringComparer nameComparer) : VirtualNode(lowerPath)
{
    public override EntryKind Kind => EntryKind.Directory;

    /// <summary>
    /// The entries that differ from the lower directory, with <see langword="null"/> for those that were deleted.
    /// Without a lower directory, these are all the entries.
    /// </summary>
    public Dictionary<string, VirtualNode?> Changes { get; } = new(nameComparer);
}
