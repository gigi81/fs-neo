namespace FileSystemNeo;

/// <summary>Gives access to the filesystem of the OS the process is running on.</summary>
public static class NativeFileSystem
{
    /// <summary>The filesystem of the current OS.</summary>
    public static BaseFileSystem Current { get; } = Create();

    private static BaseFileSystem Create()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsFileSystem();
        }

        if (OperatingSystem.IsMacOS())
        {
            return new MacFileSystem();
        }

        if (OperatingSystem.IsLinux())
        {
            return new LinuxFileSystem();
        }

        throw new PlatformNotSupportedException();
    }
}
