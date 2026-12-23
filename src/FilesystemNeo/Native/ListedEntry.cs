namespace FilesystemNeo.Native;

/// <param name="Name">The name.</param>
/// <param name="Kind">The type, without following links.</param>
/// <param name="Size">The size, when listing the directory was enough to know it.</param>
internal readonly record struct ListedEntry(string Name, EntryKind Kind, long? Size);
