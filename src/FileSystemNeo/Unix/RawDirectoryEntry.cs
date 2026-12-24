namespace FileSystemNeo.Unix;

/// <summary>What is needed of a <c>dirent</c>.</summary>
/// <param name="name">The name, in the memory of the OS: only valid until the next read. A null follows it.</param>
/// <param name="type">One of the <c>DT_</c> constants, which are the same everywhere.</param>
internal readonly ref struct RawDirectoryEntry(ReadOnlySpan<byte> name, byte type)
{
    public const byte Unknown = 0;
    public const byte Directory = 4;
    public const byte RegularFile = 8;
    public const byte SymbolicLink = 10;

    public ReadOnlySpan<byte> Name { get; } = name;

    public byte Type { get; } = type;

    public bool IsDotOrDotDot => Name.SequenceEqual("."u8) || Name.SequenceEqual(".."u8);
}
