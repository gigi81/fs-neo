using System.Runtime.InteropServices;
using FilesystemNeo.Native;

namespace FilesystemNeo.Unix;

/// <remarks>Names that are not valid UTF-8 cannot be represented faithfully as strings, so those entries are not reachable.</remarks>
internal sealed unsafe class UnixDirectoryReader(UnixFilesystem fileSystem, DirectoryHandle handle, string path) : DirectoryReader
{
    public override bool TryRead(out ListedEntry entry)
    {
        while (fileSystem.ReadNextEntry(handle, path, out var raw))
        {
            if (raw.IsDotOrDotDot)
            {
                continue;
            }

            var name = Marshal.PtrToStringUTF8((nint)raw.Name)!;
            EntryKind kind;
            long? size = null;
            switch (raw.Type)
            {
                case RawDirectoryEntry.Directory:
                    kind = EntryKind.Directory;
                    break;
                case RawDirectoryEntry.RegularFile:
                    kind = EntryKind.File;
                    break;
                case RawDirectoryEntry.SymbolicLink:
                    kind = EntryKind.Link;
                    break;
                case RawDirectoryEntry.Unknown: // Not all filesystems provide the type.
                    if (fileSystem.Stat(UnixPath.Combine(path, name), followLinks: false) is not { } stat)
                    {
                        continue; // Deleted in the meantime.
                    }

                    kind = stat.Kind;
                    size = stat.Size;
                    break;
                default:
                    kind = EntryKind.Other;
                    break;
            }

            entry = new ListedEntry(name, kind, size);
            return true;
        }

        entry = default;
        return false;
    }

    public override void Dispose() => handle.Dispose();
}
