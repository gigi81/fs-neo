using FileSystemNeo.Native;

namespace FileSystemNeo.Entries;

/// <param name="Path">The path.</param>
/// <param name="Kind">The type, without following links.</param>
/// <param name="Size">The size, when listing the directory was enough to know it.</param>
/// <param name="IsDirectory">Whether it is a directory, or a link to one.</param>
internal readonly record struct WalkedEntry(string Path, EntryKind Kind, long? Size, bool IsDirectory);
