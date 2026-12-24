using FileSystemNeo.Native;

namespace FileSystemNeo.Virtual;

/// <summary>A symbolic link, device or other special file of the lower filesystem.</summary>
internal sealed class VirtualSpecialNode(string lowerPath, EntryKind kind) : VirtualNode(lowerPath)
{
    public override EntryKind Kind => kind;
}
