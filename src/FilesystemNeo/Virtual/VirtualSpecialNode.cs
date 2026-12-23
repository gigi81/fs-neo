using FilesystemNeo.Native;

namespace FilesystemNeo.Virtual;

/// <summary>A symbolic link, device or other special file. These only exist in the lower filesystem.</summary>
internal sealed class VirtualSpecialNode(string lowerPath, EntryKind kind) : VirtualNode(lowerPath)
{
    public override EntryKind Kind => kind;
}
