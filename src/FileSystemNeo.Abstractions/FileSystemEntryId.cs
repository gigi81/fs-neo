namespace FileSystemNeo.Abstractions;

/// <summary>
/// Identifies a file or directory whatever the path used to reach it: two paths with the same identity, at the same time,
/// lead to the same thing. An identity can be reused once its owner is deleted.
/// </summary>
/// <param name="Volume">Identifies the volume.</param>
/// <param name="Index">Identifies the entry inside the volume. This is the inode number on Unix.</param>
public readonly record struct FileSystemEntryId(ulong Volume, UInt128 Index);
