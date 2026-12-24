using System.Diagnostics;
using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

/// <summary>Gives each test its own empty directory.</summary>
public abstract class FileSystemTest(FileSystemKind kind)
{
    private IDirectory? _untouched;

    protected BaseFileSystem FileSystem { get; } = kind switch
    {
        FileSystemKind.Native => NativeFileSystem.Current,
        FileSystemKind.InMemory => new InMemoryFileSystem(),
        _ => new OverlayFileSystem(),
    };

    protected IDirectory Temp { get; private set; } = null!;

    [Before(Test)]
    public async Task CreateTempDirectory()
    {
        var parent = Environment.GetEnvironmentVariable(OperatingSystem.IsWindows() ? "TEMP" : "TMPDIR") ?? "/tmp";
        Temp = FileSystem.DirectoryFromPath(parent).SubDirectory("fs-neo-" + Guid.NewGuid().ToString("N"));
        if (kind == FileSystemKind.Overlay)
        {
            // Half of the point of an overlay is what does not happen below it.
            _untouched = NativeFileSystem.Current.DirectoryFromPath(Temp.Path);
            await _untouched.Create();
        }

        await Temp.Create();
    }

    [After(Test)]
    public async Task DeleteTempDirectory()
    {
        if (_untouched is not null)
        {
            // Not recursive, so this fails if anything was written there.
            await _untouched.Delete();
        }
        else if (await Temp.Exists())
        {
            await Temp.Delete(recursive: true);
        }
    }

    protected static async Task Write(IFile file, string text, bool createParent = false)
    {
        if (createParent)
        {
            await file.Parent!.Create();
        }

        await file.Create();
        await using var stream = await file.OpenWrite();
        await stream.WriteAsync(Encoding.UTF8.GetBytes(text));
    }

    protected static async Task<string> Read(IFile file)
    {
        await using var stream = await file.OpenRead();
        return Encoding.UTF8.GetString(await ReadAll(stream));
    }

    protected static async Task<byte[]> ReadAll(Stream stream)
    {
        var content = new List<byte>();
        var buffer = new byte[1000];
        int count;
        while ((count = await stream.ReadAsync(buffer)) > 0)
        {
            content.AddRange(buffer.AsSpan(0, count));
        }

        return [.. content];
    }

    protected static async Task ShouldFail(Func<Task> action, FileSystemError error) =>
        (await action.Should().ThrowAsync<FileSystemException>()).Which.Error.Should().Be(error);

    /// <summary>Runs a shell command inside <see cref="Temp"/>, to compare with what an independent program sees.</summary>
    protected async Task<string> Shell(string command)
    {
        using var process = Process.Start(new ProcessStartInfo("/bin/sh", ["-c", command])
        {
            WorkingDirectory = Temp.Path,
            RedirectStandardOutput = true,
        })!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        process.ExitCode.Should().Be(0, "'{0}' should succeed", command);
        return output.Trim();
    }
}
