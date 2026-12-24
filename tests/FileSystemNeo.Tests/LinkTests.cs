using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

[Arguments(FileSystemKind.Native)]
[Arguments(FileSystemKind.InMemory)]
[Arguments(FileSystemKind.Overlay)]
public class LinkTests(FileSystemKind kind) : FileSystemTest(kind)
{
    [Test]
    public async Task Links_lead_to_their_target()
    {
        await Write(Temp.File("dir/file"), "content", createParent: true);
        await Temp.File("to-file").CreateSymbolicLink("dir/file");
        await Temp.SubDirectory("to-dir").CreateSymbolicLink(Temp.SubDirectory("dir").Path);
        await Temp.SubDirectory("dir/up").CreateSymbolicLink("..");

        (await Read(Temp.File("to-file"))).Should().Be("content");
        (await Read(Temp.File("to-dir/file"))).Should().Be("content");
        (await Read(Temp.File("dir/up/to-dir/up/to-file"))).Should().Be("content");
        var info = await Temp.File("to-file").GetInfo();
        info.IsSymbolicLink.Should().BeTrue();
        info.Id.Should().Be((await Temp.File("dir/file").GetInfo()).Id);
        (await Temp.SubDirectory("to-dir").Exists()).Should().BeTrue();
    }

    [Test]
    public async Task Target_is_returned_as_it_was_given()
    {
        var target = OperatingSystem.IsWindows() && FileSystem is OsFileSystem ? @"..\some\where" : "../some/where";
        var link = Temp.File("link");
        await link.CreateSymbolicLink(target);
        (await link.GetLinkTarget()).Should().Be(target);

        await Temp.File("file").Create();
        (await Temp.File("file").GetLinkTarget()).Should().BeNull();
        (await Temp.File("missing").GetLinkTarget()).Should().BeNull();
        (await Temp.GetLinkTarget()).Should().BeNull();
    }

    [Test]
    public async Task Links_never_replace_anything()
    {
        await Write(Temp.File("file"), "content");
        await ShouldFail(() => Temp.File("file").CreateSymbolicLink("other"), FileSystemError.AlreadyExists);
        await Temp.File("link").CreateSymbolicLink("file");
        await ShouldFail(() => Temp.File("link").CreateSymbolicLink("other"), FileSystemError.AlreadyExists);
        await ShouldFail(() => Temp.File("missing/link").CreateSymbolicLink("other"), FileSystemError.NotFound);
        (await Read(Temp.File("link"))).Should().Be("content");
    }

    [Test]
    public async Task Metadata_is_changed_on_the_target()
    {
        var time = new DateTimeOffset(2005, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await Temp.File("file").Create();
        await Temp.File("link").CreateSymbolicLink("file");
        await Temp.File("link").SetTimes(time);
        await Temp.File("link").SetAttributes(FileSystemAttributes.ReadOnly);
        var info = await Temp.File("file").GetInfo();
        info.LastModified.Should().Be(time);
        info.Attributes.Should().HaveFlag(FileSystemAttributes.ReadOnly);
        await Temp.File("file").SetAttributes(FileSystemAttributes.None);
    }

    [Test]
    public async Task Deleting_and_moving_a_link_leaves_the_target_alone()
    {
        await Write(Temp.File("dir/file"), "content", createParent: true);
        await Temp.SubDirectory("link").CreateSymbolicLink("dir");
        await Temp.SubDirectory("link").MoveTo(Temp.SubDirectory("moved"));
        (await Read(Temp.File("moved/file"))).Should().Be("content");
        await Temp.SubDirectory("moved").Delete(recursive: true);
        (await Temp.SubDirectory("moved").Exists()).Should().BeFalse();
        (await Read(Temp.File("dir/file"))).Should().Be("content");
    }
}
