using FilesystemNeo.Abstractions;

namespace FilesystemNeo;

/// <summary>Gives access to the filesystem of the OS the process is running on.</summary>
public static class NativeFilesystem
{
    /// <summary>The filesystem of the current OS.</summary>
    public static IFileSystem Current { get; } = Create();

    private static BaseFilesystem Create()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsFilesystem();
        }

        if (OperatingSystem.IsMacOS())
        {
            return new MacFilesystem();
        }

        if (OperatingSystem.IsLinux())
        {
            return new LinuxFilesystem();
        }

        throw new PlatformNotSupportedException();
    }
}
