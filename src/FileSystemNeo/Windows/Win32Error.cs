namespace FileSystemNeo.Windows;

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
    public const int InvalidParameter = 87;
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
    public const int PrivilegeNotHeld = 1314;
    public const int CannotResolveFileName = 1921;
}
