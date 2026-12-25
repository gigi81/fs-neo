using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

[Arguments(FileSystemKind.Native)]
[Arguments(FileSystemKind.InMemory)]
[Arguments(FileSystemKind.Overlay)]
public class DirectoryTests(FileSystemKind kind) : FileSystemTest(kind)
{
    private IDirectory Directory => Temp.SubDirectory("dir");

    [Test]
    public async Task Create_makes_the_missing_parents()
    {
        var deep = Directory.SubDirectory("a").SubDirectory("b");
        await deep.Create();
        (await deep.Exists()).Should().BeTrue();
        await deep.Create();
        await FileSystem.Root.Create();
    }

    [Test]
    public async Task Create_fails_if_a_file_is_in_the_way()
    {
        await Temp.File("dir").Create();
        await ShouldFail(() => Directory.Create(), FileSystemError.AlreadyExists);
        await FluentActions.Awaiting(() => Directory.SubDirectory("a").Create()).Should().ThrowAsync<FileSystemException>();
    }

    [Test]
    public async Task Missing_directories_are_reported()
    {
        (await Directory.Exists()).Should().BeFalse();
        await ShouldFail(() => Directory.Size().AsTask(), FileSystemError.NotFound);
        await ShouldFail(() => Directory.GetInfo().AsTask(), FileSystemError.NotFound);
        await ShouldFail(() => Directory.GetFiles().ToListAsync().AsTask(), FileSystemError.NotFound);
        await ShouldFail(() => Directory.MoveTo(Temp.SubDirectory("b")), FileSystemError.NotFound);
        await ShouldFail(() => Directory.MoveTo(Directory), FileSystemError.NotFound);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Deleting_a_missing_directory_does_nothing_if_the_parent_exists(bool recursive)
    {
        await Directory.Delete(recursive);
        await ShouldFail(() => Temp.SubDirectory("missing/dir").Delete(recursive), FileSystemError.NotFound);
        await Write(Temp.File("file"), "x");
        await FluentActions.Awaiting(() => Temp.SubDirectory("file/dir").Delete(recursive)).Should().ThrowAsync<FileSystemException>();
        (await Temp.GetEntries().CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task MoveTo_itself_does_nothing()
    {
        await Directory.Create();
        await Write(Directory.File("file"), "x");
        await Directory.MoveTo(Directory);
        (await Read(Directory.File("file"))).Should().Be("x");
    }

    [Test]
    public async Task Files_are_not_directories()
    {
        await Write(Temp.File("dir"), "x");
        (await Directory.Exists()).Should().BeFalse();
        await ShouldFail(() => Directory.Delete(), FileSystemError.NotADirectory);
        await ShouldFail(() => Directory.Delete(recursive: true), FileSystemError.NotADirectory);
        await ShouldFail(() => Directory.Size().AsTask(), FileSystemError.NotADirectory);
        await ShouldFail(() => Directory.GetInfo().AsTask(), FileSystemError.NotADirectory);
        await ShouldFail(() => Directory.GetFiles().ToListAsync().AsTask(), FileSystemError.NotADirectory);
        await ShouldFail(() => Directory.MoveTo(Temp.SubDirectory("b")), FileSystemError.NotADirectory);
        (await Read(Temp.File("dir"))).Should().Be("x");
    }

    [Test]
    public async Task Delete_only_removes_the_content_if_asked()
    {
        await Directory.SubDirectory("sub").Create();
        await Write(Directory.SubDirectory("sub").File("file"), "x");
        await ShouldFail(() => Directory.Delete(), FileSystemError.DirectoryNotEmpty);
        await Directory.Delete(recursive: true);
        (await Directory.Exists()).Should().BeFalse();
    }

    [Test]
    public async Task Entries_are_listed_by_type()
    {
        await Directory.SubDirectory("sub").Create();
        await Directory.File("file").Create();
        await Directory.SubDirectory("sub").File("nested").Create();

        var file = (await Directory.GetFiles().ToListAsync()).Should().ContainSingle().Subject;
        file.Path.Should().Be(Directory.File("file").Path);
        (await Directory.GetDirectories().ToListAsync()).Should().ContainSingle().Which.Name.Should().Be("sub");
        (await Directory.GetEntries().Select(e => e.Name).ToListAsync()).Should().BeEquivalentTo("sub", "file");
    }

    [Test]
    [Arguments(0)]
    [Arguments(127)]
    [Arguments(128)]
    [Arguments(129)]
    [Arguments(1000)]
    public async Task All_the_entries_are_listed(int count)
    {
        await Directory.Create();
        await Parallel.ForAsync(0, count, async (i, token) => await Directory.File($"{i}").Create(cancellationToken: token));
        (await Directory.GetFiles().Select(f => f.Name).ToListAsync())
            .Should().BeEquivalentTo(Enumerable.Range(0, count).Select(i => $"{i}"));
        await Directory.Delete(recursive: true);
    }

    [Test]
    public async Task Enumeration_can_be_cancelled()
    {
        await Temp.File("a").Create();
        await Temp.File("b").Create();
        using var source = new CancellationTokenSource();
        var seen = 0;
        await FluentActions.Awaiting(async () =>
        {
            await foreach (var unused in Temp.GetFiles().WithCancellation(source.Token))
            {
                seen++;
                await source.CancelAsync();
            }
        }).Should().ThrowAsync<OperationCanceledException>();
        seen.Should().Be(1);
    }

    [Test]
    public async Task Size_includes_the_descendants()
    {
        await Directory.SubDirectory("sub").Create();
        (await Directory.Size()).Should().Be(0);
        await Write(Directory.File("a"), "123");
        await Write(Directory.SubDirectory("sub").File("b"), "4567");
        (await Directory.Size()).Should().Be(7);
    }

    [Test]
    public async Task MoveTo_moves_the_content()
    {
        await Directory.Create();
        await Write(Directory.File("file"), "x");
        var destination = Temp.SubDirectory("destination");
        await Directory.MoveTo(destination);
        (await Directory.Exists()).Should().BeFalse();
        (await Read(destination.File("file"))).Should().Be("x");
    }

    [Test]
    public async Task MoveTo_never_replaces_anything()
    {
        await Directory.Create();
        await Temp.SubDirectory("destination").Create();
        await ShouldFail(() => Directory.MoveTo(Temp.SubDirectory("destination")), FileSystemError.AlreadyExists);
        (await Directory.Exists()).Should().BeTrue();
    }

    [Test]
    public async Task Roots_exist_and_are_protected()
    {
        var root = FileSystem.Root;
        (await root.Exists()).Should().BeTrue();
        root.Parent.Should().BeNull();
        root.Name.Should().Be(root.Path);
        (await FileSystem.GetRoots().Select(r => r.Path).ToListAsync()).Should().Contain(root.Path);
        root.Invoking(r => { _ = r.Delete(); }).Should().Throw<InvalidOperationException>();
    }
}
