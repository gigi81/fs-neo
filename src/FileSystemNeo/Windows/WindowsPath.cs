namespace FileSystemNeo.Windows;

/// <summary>Textual operations on paths that were already made absolute and normalized by the OS.</summary>
internal static class WindowsPath
{
    public const string Separators = @"\/";

    /// <summary>
    /// Puts a path returned by <c>GetFullPathName</c> in canonical form: roots always end with a separator, and nothing else does.
    /// </summary>
    /// <exception cref="ArgumentException">Not a path on a drive or a network share.</exception>
    public static string Canonicalize(string fullPath)
    {
        var rootLength = GetRootLength(fullPath);
        return fullPath.Length <= rootLength
            ? fullPath.TrimEnd('\\') + "\\"
            : fullPath[..rootLength] + fullPath[rootLength..].Trim('\\');
    }

    /// <param name="path">A canonical path, or the target of a link, which can be almost anything.</param>
    /// <returns>The root is empty when the path starts from the one of the current drive.</returns>
    /// <exception cref="ArgumentException">Not a path on a drive or a network share.</exception>
    public static (string? Root, string[] Names) Split(string path)
    {
        path = path.Replace('/', '\\');
        if (path is [_, ':', ..] || path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            path = FromNative(path);
            var rootLength = GetRootLength(path);
            return (path[..rootLength], GetNames(path[rootLength..]));
        }

        return (path.StartsWith('\\') ? "" : null, GetNames(path));

        static string[] GetNames(string path) =>
            path.Split('\\', StringSplitOptions.RemoveEmptyEntries).Where(name => name != ".").ToArray();
    }

    public static string? GetParent(string path)
    {
        var rootLength = GetRootLength(path);
        return path.Length <= rootLength ? null : path[..Math.Max(rootLength, path.LastIndexOf('\\'))];
    }

    public static string GetName(string path) =>
        path.Length <= GetRootLength(path) ? path : path[(path.LastIndexOf('\\') + 1)..];

    public static string Combine(string directory, string name) =>
        directory.EndsWith('\\') ? directory + name : directory + "\\" + name;

    /// <summary>Adds the prefix that lifts the limit on the length and disables any further interpretation of the path.</summary>
    public static string ToNative(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal) ? string.Concat(@"\\?\UNC\", path.AsSpan(2)) : @"\\?\" + path;

    /// <summary>The opposite of <see cref="ToNative"/>.</summary>
    public static string FromNative(string path) => Canonicalize(
        path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? string.Concat(@"\\", path.AsSpan(8))
        : path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..]
        : path);

    public static void ValidateName(string name)
    {
        // Except for the separators, the prefix added by ToNative would allow some of these, creating files that most
        // programs are not able to open or delete.
        if (name.AsSpan().ContainsAny("<>:\"/\\|?*")
            || name.AsSpan().ContainsAnyInRange('\0', '\x1F')
            || name[^1] is '.' or ' '
            || IsReserved(name))
        {
            throw new ArgumentException($"Not a valid name for a file or directory: '{name}'.", nameof(name));
        }
    }

    private static bool IsReserved(string name)
    {
        var dot = name.IndexOf('.');
        var stem = (dot < 0 ? name : name[..dot]).TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            || (stem.Length == 4
                && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
                && stem[3] is (>= '0' and <= '9') or '¹' or '²' or '³');
    }

    /// <summary>Gets the length of <c>C:\</c> or <c>\\server\share\</c>, final separator included even if missing.</summary>
    private static int GetRootLength(string path)
    {
        if (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':')
        {
            return 3;
        }

        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            var serverEnd = path.IndexOf('\\', 2);

            // This leaves out the device paths too: \\.\ and \\?\
            if (serverEnd > 2 && path[2..serverEnd] is not ("." or "?") && serverEnd + 1 < path.Length && path[serverEnd + 1] != '\\')
            {
                var shareEnd = path.IndexOf('\\', serverEnd + 1);
                return (shareEnd < 0 ? path.Length : shareEnd) + 1;
            }
        }

        throw new ArgumentException($"Only paths on drives and network shares are supported: '{path}'.", nameof(path));
    }
}
