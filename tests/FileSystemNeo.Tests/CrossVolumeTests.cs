using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

/// <summary>Only Linux always has two volumes to try with.</summary>
[ExcludeOn(TUnit.Core.Enums.OS.Windows | TUnit.Core.Enums.OS.MacOS)]
public class CrossVolumeTests() : FileSystemTest(FileSystemKind.Native)
{
    private static readonly MoveOptions NoCopy = new() { AllowCopy = false };

    private IDirectory Other { get; set; } = null!;

    [Before(Test)]
    public async Task CreateOther()
    {
        var memory = FileSystem.DirectoryFromPath("/dev/shm");
        Skip.When(!await memory.Exists(), "There is no other volume.");
        Skip.When(
            (await memory.GetInfo()).Id!.Value.Volume == (await FileSystem.TempDirectory.GetInfo()).Id!.Value.Volume,
            "Both are on the same volume.");
        Other = memory.SubDirectory("fs-neo-" + Guid.NewGuid().ToString("N"));
        await Other.Create();
    }

    [After(Test)]
    public async Task DeleteOther()
    {
        if (Other is not null)
        {
            await Shell($"chmod -R u+rwx {Other.Path} && rm -r {Other.Path}");
        }
    }

    [Test]
    public async Task Files_are_moved()
    {
        await Write(Temp.File("file"), "content");
        await Temp.File("file").SetPermissions(UnixPermissions.UserRead);
        await ShouldFail(() => Temp.File("file").MoveTo(Other.File("file"), NoCopy), FileSystemError.DifferentVolume);
        (await Other.IsEmpty()).Should().BeTrue();
        var log = new ProgressLog();
        await Temp.File("file").MoveTo(Other.File("file"), new MoveOptions { Progress = log });
        (await Read(Other.File("file"))).Should().Be("content");
        (await Other.File("file").GetInfo()).Permissions.Should().Be(UnixPermissions.UserRead);
        (await Temp.IsEmpty()).Should().BeTrue();
        log.Reports[^1].FilesCopied.Should().Be(1);
    }

    [Test]
    public async Task Existing_files_are_only_replaced_if_asked()
    {
        await Write(Temp.File("file"), "new");
        await Write(Other.File("file"), "old");
        await ShouldFail(() => Temp.File("file").MoveTo(Other.File("file")), FileSystemError.AlreadyExists);
        (await Read(Other.File("file"))).Should().Be("old");
        await Temp.File("file").MoveTo(Other.File("file"), overwrite: true);
        (await Read(Other.File("file"))).Should().Be("new");
        (await Other.GetEntries().CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task An_interrupted_move_changes_nothing()
    {
        await Temp.File("file").WriteAllBytes(new byte[1_000_000]);
        await Write(Other.File("file"), "precious");
        var options = new MoveOptions { Overwrite = true, Progress = new ProgressLog(_ => throw new InvalidOperationException()) };
        await FluentActions.Awaiting(() => Temp.File("file").MoveTo(Other.File("file"), options))
            .Should().ThrowAsync<InvalidOperationException>();
        (await Read(Other.File("file"))).Should().Be("precious");
        (await Other.GetEntries().CountAsync()).Should().Be(1);
        (await Temp.File("file").Size()).Should().Be(1_000_000);
    }

    [Test]
    public async Task Links_are_moved_as_they_are()
    {
        await Write(Temp.File("file"), "content");
        await Temp.File("link").CreateSymbolicLink(Temp.File("file").Path);
        await Temp.File("link").MoveTo(Other.File("link"));
        (await Other.File("link").GetLinkTarget()).Should().Be(Temp.File("file").Path);
        (await Temp.File("link").Exists()).Should().BeFalse();
        (await Read(Temp.File("file"))).Should().Be("content");

        await Temp.SubDirectory("to-dir").CreateSymbolicLink(".");
        await Temp.SubDirectory("to-dir").MoveTo(Other.SubDirectory("to-dir"));
        (await Other.SubDirectory("to-dir").GetLinkTarget()).Should().Be(".");
        (await Temp.GetEntries().CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task Directories_are_moved()
    {
        await Shell("mkdir -p tree/closed && echo x > tree/closed/file && ln -s closed tree/link && chmod 500 tree/closed && chmod 4751 tree/closed/file");
        var tree = Temp.SubDirectory("tree");
        await ShouldFail(() => tree.MoveTo(Other.SubDirectory("tree"), NoCopy), FileSystemError.DifferentVolume);
        await tree.CopyTo(Other.SubDirectory("copy"));
        (await Shell($"cd {Other.Path}/copy && stat -c '%n %a' closed closed/file")).Should().Be("closed 500\nclosed/file 751");

        await Shell("chmod 700 tree/closed");
        await tree.MoveTo(Other.SubDirectory("tree"));
        (await Temp.IsEmpty()).Should().BeTrue();
        (await Shell($"cat {Other.Path}/tree/link/file")).Should().Be("x");
        (await Other.GetEntries().CountAsync()).Should().Be(2);
    }

    [Test]
    public async Task A_directory_that_cannot_be_copied_stays()
    {
        await Shell("mkdir tree && echo x > tree/file && mkfifo tree/pipe");
        await ShouldFail(() => Temp.SubDirectory("tree").MoveTo(Other.SubDirectory("tree")), FileSystemError.NotSupported);
        (await Other.IsEmpty()).Should().BeTrue();
        (await Temp.SubDirectory("tree").GetEntries().CountAsync()).Should().Be(2);
    }
}
