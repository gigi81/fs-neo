namespace FilesystemNeo.Unix;

/// <summary>What is needed of a <c>dirent</c>.</summary>
/// <param name="name">Points to the null-terminated name. Valid until the next read.</param>
/// <param name="type">One of the <c>DT_</c> constants, which are the same everywhere.</param>
internal readonly unsafe struct RawDirectoryEntry(byte* name, byte type)
{
    public const byte Unknown = 0;
    public const byte Directory = 4;
    public const byte RegularFile = 8;
    public const byte SymbolicLink = 10;

    public byte* Name { get; } = name;

    public byte Type { get; } = type;

    public bool IsDotOrDotDot => Name[0] == '.' && (Name[1] == 0 || (Name[1] == '.' && Name[2] == 0));
}
