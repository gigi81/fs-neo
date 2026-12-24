using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace FileSystemNeo.Windows;

/// <summary>Reads the <c>REPARSE_DATA_BUFFER</c> of symbolic links and junctions.</summary>
internal static class ReparsePoint
{
    public const int MaxSize = 16 * 1024;

    private const uint SymbolicLink = 0xA000000C;
    private const uint Junction = 0xA0000003;

    /// <summary>Gets the target, or <see langword="null"/> if it is not a path.</summary>
    public static string? GetTarget(ReadOnlySpan<byte> data)
    {
        var tag = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (tag is not (SymbolicLink or Junction))
        {
            return null;
        }

        // Symbolic links have some flags between the header and the names.
        var names = data[(tag == SymbolicLink ? 20 : 16)..];
        if (tag == SymbolicLink && GetName(names, data[12..]) is { Length: > 0 } displayName)
        {
            return displayName; // What was asked for when the link was created.
        }

        const string NativePrefix = @"\??\";
        var name = GetName(names, data[8..]);
        if (!name.StartsWith(NativePrefix, StringComparison.Ordinal))
        {
            return name;
        }

        name = name[NativePrefix.Length..];
        return name.StartsWith(@"UNC\", StringComparison.Ordinal) ? string.Concat(@"\\", name.AsSpan(4))
            : name is [_, ':', ..] ? name
            : null; // A volume without a drive letter.
    }

    private static string GetName(ReadOnlySpan<byte> names, ReadOnlySpan<byte> location)
    {
        var offset = BinaryPrimitives.ReadUInt16LittleEndian(location);
        var length = BinaryPrimitives.ReadUInt16LittleEndian(location[2..]);
        return new string(MemoryMarshal.Cast<byte, char>(names.Slice(offset, length)));
    }
}
