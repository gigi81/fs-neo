using System.Runtime.InteropServices;
using FileSystemNeo.Unix;

namespace FileSystemNeo;

public sealed partial class LinuxFileSystem
{
    private static partial class Native
    {
        // Variadic, but on Linux that makes no difference for integer arguments.
        [LibraryImport(Libc.Library, EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int Open(string path, int flags, uint mode);

        [LibraryImport(Libc.Library, EntryPoint = "openat", SetLastError = true)]
        public static partial int OpenAt(int directory, ReadOnlySpan<byte> name, int flags, uint mode);

        [LibraryImport(Libc.Library, EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int StatPath(int directory, string path, int flags, uint mask, out StatBuffer buffer);

        [LibraryImport(Libc.Library, EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int StatHandle(SafeHandle fd, string path, int flags, uint mask, out StatBuffer buffer);

        [LibraryImport(Libc.Library, EntryPoint = "fstatfs", SetLastError = true)]
        public static partial int StatFileSystem(SafeHandle fd, Span<long> buffer);

        [LibraryImport(Libc.Library, EntryPoint = "fallocate", SetLastError = true)]
        public static partial int Allocate(SafeHandle fd, int mode, long offset, long length);

        [LibraryImport(Libc.Library, EntryPoint = "copy_file_range", SetLastError = true)]
        public static partial nint CopyRange(
            SafeHandle source, ref long sourceOffset, SafeHandle destination, ref long destinationOffset, nuint count, uint flags);

        [LibraryImport(Libc.Library, EntryPoint = "fdopendir", SetLastError = true)]
        public static partial nint OpenDirectoryStream(int fd);

        [LibraryImport(Libc.Library, EntryPoint = "readdir", SetLastError = true)]
        public static unsafe partial DirectoryEntry* ReadDirectory(SafeHandle directory);

        [LibraryImport(Libc.Library, EntryPoint = "renameat2", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        public static partial int RenameAt2(
            int sourceDirectory, string source, int destinationDirectory, string destination, uint flags);
    }
}
