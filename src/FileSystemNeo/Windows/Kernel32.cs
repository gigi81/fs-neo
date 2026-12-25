using System.Runtime.InteropServices;

namespace FileSystemNeo.Windows;

internal static partial class Kernel32
{
    private const string Library = "kernel32";

    public const uint FILE_APPEND_DATA = 0x4;
    public const uint FILE_READ_ATTRIBUTES = 0x80;
    public const uint FILE_WRITE_ATTRIBUTES = 0x100;
    public const uint SYNCHRONIZE = 0x100000;
    public const uint GENERIC_WRITE = 0x40000000;
    public const uint GENERIC_READ = 0x80000000;

    /// <summary><c>FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE</c></summary>
    public const uint SHARE_ALL = 7;

    public const uint CREATE_NEW = 1;
    public const uint CREATE_ALWAYS = 2;
    public const uint OPEN_EXISTING = 3;
    public const uint OPEN_ALWAYS = 4;
    public const uint TRUNCATE_EXISTING = 5;

    public const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
    public const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
    public const uint FILE_FLAG_OVERLAPPED = 0x40000000;

    public const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
    public const uint FILE_ATTRIBUTE_NORMAL = 0x80;
    public const uint FILE_ATTRIBUTE_REPARSE_POINT = 0x400;

    public const uint FILE_TYPE_DISK = 1;

    public const int FileBasicInfoClass = 0;
    public const int FileAllocationInfo = 5;
    public const int FileEndOfFileInfo = 6;
    public const int FileAttributeTagInfo = 9;
    public const int FileIdInfoClass = 18;

    public const uint FSCTL_GET_REPARSE_POINT = 0x900A8;

    public const uint SYMBOLIC_LINK_FLAG_DIRECTORY = 1;
    public const uint SYMBOLIC_LINK_FLAG_ALLOW_UNPRIVILEGED_CREATE = 2;

    public const uint MOVEFILE_REPLACE_EXISTING = 1;
    public const uint COPY_FILE_FAIL_IF_EXISTS = 1;
    public const uint PROGRESS_CONTINUE = 0;
    public const uint PROGRESS_CANCEL = 1;

    public const int FindExInfoBasic = 1;
    public const int FindExSearchNameMatch = 0;
    public const uint FIND_FIRST_EX_LARGE_FETCH = 2;

    [LibraryImport(Library, EntryPoint = "CloseHandle")]
    public static partial int CloseHandle(nint handle);

    [LibraryImport(Library, EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFile(
        string path, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport(Library, EntryPoint = "ReadFile", SetLastError = true)]
    public static unsafe partial int ReadFile(SafeHandle file, byte* buffer, uint count, uint* read, NativeOverlapped* overlapped);

    [LibraryImport(Library, EntryPoint = "WriteFile", SetLastError = true)]
    public static unsafe partial int WriteFile(SafeHandle file, byte* buffer, uint count, uint* written, NativeOverlapped* overlapped);

    [LibraryImport(Library, EntryPoint = "GetOverlappedResult", SetLastError = true)]
    public static unsafe partial int GetOverlappedResult(SafeHandle file, NativeOverlapped* overlapped, uint* transferred, int wait);

    [LibraryImport(Library, EntryPoint = "CancelIoEx", SetLastError = true)]
    public static unsafe partial int CancelIoEx(SafeHandle file, NativeOverlapped* overlapped);

    [LibraryImport(Library, EntryPoint = "GetFileType", SetLastError = true)]
    public static partial uint GetFileType(SafeHandle file);

    [LibraryImport(Library, EntryPoint = "GetFileSizeEx", SetLastError = true)]
    public static partial int GetFileSize(SafeHandle file, out long size);

    [LibraryImport(Library, EntryPoint = "FlushFileBuffers", SetLastError = true)]
    public static partial int FlushFileBuffers(SafeHandle file);

    [LibraryImport(Library, EntryPoint = "SetFileInformationByHandle", SetLastError = true)]
    public static partial int SetFileInformation(SafeHandle file, int infoClass, in long info, uint size);

    [LibraryImport(Library, EntryPoint = "SetFileInformationByHandle", SetLastError = true)]
    public static partial int SetFileInformation(SafeHandle file, int infoClass, in FileBasicInfo info, uint size);

    [LibraryImport(Library, EntryPoint = "GetFileInformationByHandle", SetLastError = true)]
    public static partial int GetFileInformation(SafeHandle file, out ByHandleFileInformation info);

    [LibraryImport(Library, EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    public static partial int GetFileInformationEx(SafeHandle file, int infoClass, out AttributeTagInfo info, uint size);

    [LibraryImport(Library, EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    public static partial int GetFileInformationEx(SafeHandle file, int infoClass, out FileIdInfo info, uint size);

    [LibraryImport(Library, EntryPoint = "DeviceIoControl", SetLastError = true)]
    public static partial int DeviceControl(
        SafeHandle device, uint code, nint input, uint inputSize, Span<byte> output, uint outputSize, out uint returned, nint overlapped);

    /// <returns>A <c>BOOLEAN</c>, which unlike the more common <c>BOOL</c> has a single byte.</returns>
    [LibraryImport(Library, EntryPoint = "CreateSymbolicLinkW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial byte CreateSymbolicLink(string path, string target, uint flags);

    [LibraryImport(Library, EntryPoint = "GetTempPathW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint GetTempPath(uint length, Span<char> buffer);

    [LibraryImport(Library, EntryPoint = "DeleteFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int DeleteFile(string path);

    [LibraryImport(Library, EntryPoint = "CreateDirectoryW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int CreateDirectory(string path, nint security);

    [LibraryImport(Library, EntryPoint = "RemoveDirectoryW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RemoveDirectory(string path);

    [LibraryImport(Library, EntryPoint = "MoveFileExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int MoveFile(string source, string destination, uint flags);

    /// <param name="source">The source.</param>
    /// <param name="destination">The destination.</param>
    /// <param name="progress">A <see cref="CopyProgressRoutine"/>, or zero.</param>
    /// <param name="data">What to pass to the callback.</param>
    /// <param name="cancel">Points to a <c>BOOL</c> that is read during the copy, so it must not move.</param>
    /// <param name="flags">The flags.</param>
    [LibraryImport(Library, EntryPoint = "CopyFileExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int CopyFile(string source, string destination, nint progress, nint data, nint cancel, uint flags);

    [LibraryImport(Library, EntryPoint = "FindFirstFileExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindFirstFile(
        string pattern, int infoLevel, ref FindData data, int searchOperation, nint filter, uint flags);

    [LibraryImport(Library, EntryPoint = "FindNextFileW", SetLastError = true)]
    public static partial int FindNextFile(SafeHandle find, ref FindData data);

    [LibraryImport(Library, EntryPoint = "FindClose")]
    public static partial int FindClose(nint find);

    [LibraryImport(Library, EntryPoint = "GetFullPathNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint GetFullPathName(string path, uint length, Span<char> buffer, nint filePart);

    [LibraryImport(Library, EntryPoint = "GetSystemWindowsDirectoryW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint GetSystemWindowsDirectory(Span<char> buffer, uint length);

    [LibraryImport(Library, EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint GetFinalPathName(SafeHandle file, Span<char> buffer, uint length, uint flags);

    [LibraryImport(Library, EntryPoint = "GetLogicalDrives", SetLastError = true)]
    public static partial uint GetLogicalDrives();
}
