using FileSystemNeo.Native;

namespace FileSystemNeo.Virtual;

/// <summary>A symbolic link that only exists in memory.</summary>
internal sealed class VirtualLink(string target) : VirtualNode(null)
{
    public override EntryKind Kind => EntryKind.Link;

    public string Target => target;
}
