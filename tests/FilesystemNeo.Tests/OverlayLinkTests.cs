using FilesystemNeo.Abstractions;

namespace FilesystemNeo.Tests;

[ExcludeOn(TUnit.Core.Enums.OS.Windows)]
public class OverlayLinkTests() : FilesystemTest(FilesystemKind.Native)
{
    private IDirectory Over { get; set; } = null!;

    [Before(Test)]
    public async Task CreateLinks()
    {
        await Shell("mkdir -p dir/sub && printf 123 > dir/file && ln -s dir relative && ln -s \"$PWD/dir\" absolute && ln -s dir/file to-file && ln -s dir/sub/../../dir up && ln -s missing dangling && ln -s loop loop");
        Over = new OverlayFilesystem().DirectoryFromPath(Temp.Path);
    }

    [Test]
    public async Task Changes_are_visible_through_links()
    {
        await Write(Over.SubDirectory("dir").File("file"), "changed");
        foreach (var link in new[] { "relative", "absolute", "up" })
        {
            (await Read(Over.SubDirectory(link).File("file"))).Should().Be("changed");
        }

        (await Read(Over.File("to-file"))).Should().Be("changed");
        await Write(Over.SubDirectory("absolute").File("new"), "new");
        (await Read(Over.SubDirectory("dir").File("new"))).Should().Be("new");
        (await Shell("cat dir/file; ls dir")).Should().Be("123file\nsub");
    }

    [Test]
    public async Task Links_are_treated_like_the_real_ones()
    {
        foreach (var name in new[] { "relative", "absolute", "to-file", "up", "dangling", "loop" })
        {
            (await Over.File(name).Exists()).Should().Be(await Temp.File(name).Exists(), name);
            (await Over.SubDirectory(name).Exists()).Should().Be(await Temp.SubDirectory(name).Exists(), name);
        }

        (await Over.File("to-file").GetInfo()).Should().Be(await Temp.File("to-file").GetInfo());
        (await Over.SubDirectory("dir").Size()).Should().Be(3);
        await Over.SubDirectory("relative").Delete(recursive: true);
        (await Over.SubDirectory("relative").Exists()).Should().BeFalse();
        (await Read(Over.SubDirectory("dir").File("file"))).Should().Be("123");
    }

    [Test]
    public async Task Links_to_what_was_deleted_are_dangling()
    {
        await Over.SubDirectory("dir").Delete(recursive: true);
        (await Over.SubDirectory("relative").Exists()).Should().BeFalse();
        await Write(Over.File("dangling"), "created");
        (await Read(Over.File("missing"))).Should().Be("created");
        (await Temp.File("missing").Exists()).Should().BeFalse();
    }

    [Test]
    public async Task Devices_can_only_be_read()
    {
        var device = new OverlayFilesystem().FileFromPath("/dev/null");
        await using (var stream = await device.OpenRead())
        {
            (await stream.ReadAsync(new byte[1])).Should().Be(0);
        }

        await ShouldFail(() => device.OpenWrite(), FileSystemError.NotSupported);
    }
}
