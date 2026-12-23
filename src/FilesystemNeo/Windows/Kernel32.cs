using System.Runtime.InteropServices;

namespace FilesystemNeo.Windows;

internal static unsafe partial class Kernel32
{
    private const string Library = "kernel32";

    public const uint FILE_APPEND_DATA = 0x4;
    public const uint FILE_READ_ATTRIBUTES = 0x80;
    public const uint SYNCHRONIZE = 0x100000;
    public const uint GENERIC_WRITE = 0x40000000;
    public const uint GENERIC_READ = 0x80000000;

    public const uint FILE_SHARE_READ = 1;

    /// <summary><c>FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE</c></summary>
    public const uint SHARE_ALL = 7;

    public const uint CREATE_NEW = 1;
    public const uint CREATE_ALWAYS = 2;
    public const uint OPEN_EXISTING = 3;
    public const uint OPEN_ALWAYS = 4;

    public const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
    public const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
    public const uint FILE_FLAG_OVERLAPPED = 0x40000000;

    public const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
    public const uint FILE_ATTRIBUTE_REPARSE_POINT = 0x400;

    public const uint FILE_TYPE_DISK = 1;

    public const int FileEndOfFileInfo = 6;
    public const int FileAttributeTagInfo = 9;

    public const uint MOVEFILE_REPLACE_EXISTING = 1;
    public const uint MOVEFILE_COPY_ALLOWED = 2;
    public const uint COPY_FILE_FAIL_IF_EXISTS = 1;

    public const int FindExInfoBasic = 1;
    public const int FindExSearchNameMatch = 0;
    public const uint FIND_FIRST_EX_LARGE_FETCH = 2;

    [LibraryImport(Library, EntryPoint = "CloseHandle")]
    public static partial int CloseHandle(nint handle);

    [LibraryImport(Library, EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFile(
        string path, uint access, uint share, void* security, uint disposition, uint flags, nint template);

    [LibraryImport(Library, EntryPoint = "ReadFile", SetLastError = true)]
    public static partial int ReadFile(SafeHandle file, byte* buffer, uint count, uint* read, NativeOverlapped* overlapped);

    [LibraryImport(Library, EntryPoint = "WriteFile", SetLastError = true)]
    public static partial int WriteFile(SafeHandle file, byte* buffer, uint count, uint* written, NativeOverlapped* overlapped);

    [LibraryImport(Library, EntryPoint = "GetOverlappedResult", SetLastError = true)]
    public static partial int GetOverlappedResult(SafeHandle file, NativeOverlapped* overlapped, uint* transferred, int wait);

    [LibraryImport(Library, EntryPoint = "CancelIoEx", SetLastError = true)]
    public static partial int CancelIoEx(SafeHandle file, NativeOverlapped* overlapped);

    [LibraryImport(Library, EntryPoint = "GetFileType", SetLastError = true)]
    public static partial uint GetFileType(SafeHandle file);

    [LibraryImport(Library, EntryPoint = "GetFileSizeEx", SetLastError = true)]
    public static partial int GetFileSize(SafeHandle file, long* size);

    [LibraryImport(Library, EntryPoint = "SetFileInformationByHandle", SetLastError = true)]
    public static partial int SetFileInformation(SafeHandle file, int infoClass, void* info, uint size);

    [LibraryImport(Library, EntryPoint = "GetFileInformationByHandle", SetLastError = true)]
    public static partial int GetFileInformation(SafeHandle file, ByHandleFileInformation* info);

    [LibraryImport(Library, EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    public static partial int GetFileInformationEx(SafeHandle file, int infoClass, void* info, uint size);

    [LibraryImport(Library, EntryPoint = "DeleteFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int DeleteFile(string path);

    [LibraryImport(Library, EntryPoint = "CreateDirectoryW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int CreateDirectory(string path, void* security);

    [LibraryImport(Library, EntryPoint = "RemoveDirectoryW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RemoveDirectory(string path);

    [LibraryImport(Library, EntryPoint = "MoveFileExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int MoveFile(string source, string destination, uint flags);

    [LibraryImport(Library, EntryPoint = "CopyFileExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int CopyFile(string source, string destination, void* progress, void* data, int* cancel, uint flags);

    [LibraryImport(Library, EntryPoint = "FindFirstFileExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindFirstFile(
        string pattern, int infoLevel, FindData* data, int searchOperation, void* filter, uint flags);

    [LibraryImport(Library, EntryPoint = "FindNextFileW", SetLastError = true)]
    public static partial int FindNextFile(SafeHandle find, FindData* data);

    [LibraryImport(Library, EntryPoint = "FindClose")]
    public static partial int FindClose(nint find);

    [LibraryImport(Library, EntryPoint = "GetFullPathNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint GetFullPathName(string path, uint length, char* buffer, char** filePart);

    [LibraryImport(Library, EntryPoint = "GetSystemWindowsDirectoryW", SetLastError = true)]
    public static partial uint GetSystemWindowsDirectory(char* buffer, uint length);

    [LibraryImport(Library, EntryPoint = "GetLogicalDrives", SetLastError = true)]
    public static partial uint GetLogicalDrives();

    /// <summary><c>FILETIME</c>, which is only aligned to 4 bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FileTime
    {
        public uint Low;
        public uint High;

        public readonly DateTimeOffset ToTime()
        {
            // Clamped to what .NET can represent.
            var ticks = Math.Clamp((long)(((ulong)High << 32) | Low), 0, DateTime.MaxValue.ToFileTimeUtc());
            return new DateTimeOffset(DateTime.FromFileTimeUtc(ticks));
        }
    }

    /// <summary><c>BY_HANDLE_FILE_INFORMATION</c></summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ByHandleFileInformation
    {
        public uint Attributes;
        public FileTime Created;
        public FileTime Accessed;
        public FileTime Modified;
        public uint VolumeSerialNumber;
        public uint SizeHigh;
        public uint SizeLow;
        public uint LinkCount;
        public uint IndexHigh;
        public uint IndexLow;
    }

    /// <summary><c>FILE_ATTRIBUTE_TAG_INFO</c></summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct AttributeTagInfo
    {
        public uint Attributes;
        public uint ReparseTag;
    }

    /// <summary><c>WIN32_FIND_DATAW</c></summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FindData
    {
        public uint Attributes;
        public FileTime Created;
        public FileTime Accessed;
        public FileTime Modified;
        public uint SizeHigh;
        public uint SizeLow;
        public uint ReparseTag;
        public uint Reserved;
        public fixed ushort Name[260];
        public fixed ushort AlternateName[14];
    }
}

internal static class Win32Error
{
    public const int FileNotFound = 2;
    public const int PathNotFound = 3;
    public const int AccessDenied = 5;
    public const int NotSameDevice = 17;
    public const int NoMoreFiles = 18;
    public const int WriteProtect = 19;
    public const int NotReady = 21;
    public const int SharingViolation = 32;
    public const int LockViolation = 33;
    public const int HandleEof = 38;
    public const int HandleDiskFull = 39;
    public const int NotSupported = 50;
    public const int BadNetworkPath = 53;
    public const int BadNetworkName = 67;
    public const int FileExists = 80;
    public const int BrokenPipe = 109;
    public const int DiskFull = 112;
    public const int InvalidName = 123;
    public const int DirectoryNotEmpty = 145;
    public const int BadPathName = 161;
    public const int AlreadyExists = 183;
    public const int FileNameTooLong = 206;
    public const int Directory = 267;
    public const int OperationAborted = 995;
    public const int IoPending = 997;
    public const int RequestAborted = 1235;
    public const int DiskQuotaExceeded = 1295;
    public const int CannotResolveFileName = 1921;
}

/// <summary>Owns a handle returned by <c>CreateFile</c>.</summary>
internal sealed class WindowsHandle : SafeHandle
{
    public WindowsHandle(nint file)
        : base(-1, ownsHandle: true) => SetHandle(file);

    public override bool IsInvalid => handle is 0 or -1;

    protected override bool ReleaseHandle() => Kernel32.CloseHandle(handle) != 0;
}

/// <summary>Owns a handle returned by <c>FindFirstFile</c>.</summary>
internal sealed class FindHandle : SafeHandle
{
    public FindHandle(nint find)
        : base(-1, ownsHandle: true) => SetHandle(find);

    public override bool IsInvalid => handle is 0 or -1;

    protected override bool ReleaseHandle() => Kernel32.FindClose(handle) != 0;
}
