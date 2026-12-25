using System.Runtime.InteropServices;
using FileSystemNeo.Unix;

namespace FileSystemNeo;

public sealed partial class MacFileSystem
{
    private static partial class Native
    {
        // The mode is a variadic argument. On Apple's ARM64 those always go on the stack, unlike normal arguments that
        // only end up there when the eight registers are taken: hence the padding.
        [LibraryImport(Libc.Library, EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int OpenArm64(
            string path, int flags, nint pad2, nint pad3, nint pad4, nint pad5, nint pad6, nint pad7, nuint mode);

        [LibraryImport(Libc.Library, EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int OpenX64(string path, int flags, uint mode);

        // Variadic too.
        [LibraryImport(Libc.Library, EntryPoint = "fcntl", SetLastError = true)]
        public static partial int ControlArm64(
            SafeHandle fd, int command, nint pad2, nint pad3, nint pad4, nint pad5, nint pad6, nint pad7, ref PreallocationRequest argument);

        [LibraryImport(Libc.Library, EntryPoint = "fcntl", SetLastError = true)]
        public static partial int ControlX64(SafeHandle fd, int command, ref PreallocationRequest argument);

        /// <summary>For the commands without an argument, which are not affected by any of that.</summary>
        [LibraryImport(Libc.Library, EntryPoint = "fcntl", SetLastError = true)]
        public static partial int Control(SafeHandle fd, int command);

        [LibraryImport(Libc.Library, EntryPoint = "chflags", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int SetFlags(string path, uint flags);

        [LibraryImport(Libc.Library, EntryPoint = "setattrlist", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int SetAttributeList(string path, in AttributeList list, ReadOnlySpan<long> values, nuint size, nuint options);

        // Never used to create files, so there is no variadic argument to pass.
        [LibraryImport(Libc.Library, EntryPoint = "openat", SetLastError = true)]
        public static partial int OpenAt(int directory, ReadOnlySpan<byte> name, int flags);

        [LibraryImport(Libc.Library, EntryPoint = "stat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int Stat(string path, out StatBuffer buffer);

        [LibraryImport(Libc.Library, EntryPoint = "stat$INODE64", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int StatX64(string path, out StatBuffer buffer);

        [LibraryImport(Libc.Library, EntryPoint = "lstat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int LStat(string path, out StatBuffer buffer);

        [LibraryImport(Libc.Library, EntryPoint = "lstat$INODE64", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int LStatX64(string path, out StatBuffer buffer);

        [LibraryImport(Libc.Library, EntryPoint = "fstat", SetLastError = true)]
        public static partial int FStat(SafeHandle fd, out StatBuffer buffer);

        [LibraryImport(Libc.Library, EntryPoint = "fstat$INODE64", SetLastError = true)]
        public static partial int FStatX64(SafeHandle fd, out StatBuffer buffer);

        [LibraryImport(Libc.Library, EntryPoint = "fdopendir", SetLastError = true)]
        public static partial nint OpenDirectoryStream(int fd);

        [LibraryImport(Libc.Library, EntryPoint = "fdopendir$INODE64", SetLastError = true)]
        public static partial nint OpenDirectoryStreamX64(int fd);

        [LibraryImport(Libc.Library, EntryPoint = "readdir", SetLastError = true)]
        public static unsafe partial DirectoryEntry* ReadDirectory(SafeHandle directory);

        [LibraryImport(Libc.Library, EntryPoint = "readdir$INODE64", SetLastError = true)]
        public static unsafe partial DirectoryEntry* ReadDirectoryX64(SafeHandle directory);

        [LibraryImport(Libc.Library, EntryPoint = "renamex_np", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int RenameExtended(string source, string destination, uint flags);
    }
}
