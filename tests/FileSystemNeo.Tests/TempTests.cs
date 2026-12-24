using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

public class TempTests
{
    [Test]
    [Arguments(FileSystemKind.Native)]
    [Arguments(FileSystemKind.InMemory)]
    [Arguments(FileSystemKind.Overlay)]
    public async Task Temporary_entries_disappear_when_disposed(FileSystemKind kind)
    {
        BaseFileSystem fileSystem = kind switch
        {
            FileSystemKind.Native => NativeFileSystem.Current,
            FileSystemKind.InMemory => new InMemoryFileSystem(),
            _ => new OverlayFileSystem(),
        };
        var file = await fileSystem.CreateTempFile("fs-neo-");
        var directory = await fileSystem.CreateTempDirectory("fs-neo-");
        file.Name.Should().StartWith("fs-neo-");
        file.Parent!.Path.Should().Be(fileSystem.TempDirectory.Path);
        (await file.Size()).Should().Be(0);
        if (fileSystem.HasPermissions)
        {
            (await file.GetInfo()).Permissions.Should().Be(UnixPermissions.UserRead | UnixPermissions.UserWrite);
            (await directory.GetInfo()).Permissions
                .Should().Be(UnixPermissions.UserRead | UnixPermissions.UserWrite | UnixPermissions.UserExecute);
        }

        await directory.SubDirectory("a/b").Create();
        await directory.File("a/b/c").WriteAllText("text");
        await file.DisposeAsync();
        await directory.DisposeAsync();
        (await file.Exists()).Should().BeFalse();
        (await directory.Exists()).Should().BeFalse();
        await file.DisposeAsync();
        await directory.DisposeAsync();
    }

    [Test]
    public async Task Moved_entries_are_kept()
    {
        var fileSystem = new InMemoryFileSystem();
        await using (var file = await fileSystem.CreateTempFile())
        {
            await file.MoveTo(fileSystem.FileFromPath("/kept"));
        }

        (await fileSystem.FileFromPath("/kept").Exists()).Should().BeTrue();
        fileSystem.Invoking(f => { _ = f.CreateTempFile("../a"); }).Should().Throw<ArgumentException>();
    }
}
