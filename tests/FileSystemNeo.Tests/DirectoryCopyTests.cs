using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

[Arguments(FileSystemKind.Native)]
[Arguments(FileSystemKind.InMemory)]
[Arguments(FileSystemKind.Overlay)]
public class DirectoryCopyTests(FileSystemKind kind) : FileSystemTest(kind)
{
    private IDirectory Tree => Temp.SubDirectory("tree");

    private IDirectory Copy => Temp.SubDirectory("copy");

    private async Task CreateTree()
    {
        await Tree.SubDirectory("a/empty").Create();
        await Write(Tree.File("a/deep.txt"), "deep");
        await Write(Tree.File("top.txt"), "top");
    }

    private static async Task<List<string>> List(IDirectory directory) =>
        await directory.GetEntries(new ListOptions { Recursive = true, FollowLinks = false })
            .Select(entry => directory.GetRelativePath(entry).Replace('\\', '/')).Order().ToListAsync();

    [Test]
    public async Task CopyTo_copies_everything()
    {
        await CreateTree();
        var time = new DateTimeOffset(2005, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await Tree.SubDirectory("a").SetTimes(time);
        var copy = Temp.SubDirectory("new/parents/copy");
        await Tree.CopyTo(copy);
        (await List(copy)).Should().Equal(await List(Tree)).And.HaveCount(4);
        (await Read(copy.File("a/deep.txt"))).Should().Be("deep");
        (await copy.SubDirectory("a").GetInfo()).LastModified.Should().Be(time);
    }

    [Test]
    public async Task CopyTo_only_accepts_an_empty_destination_unless_told_otherwise()
    {
        await CreateTree();
        await Copy.Create();
        await Tree.CopyTo(Copy);
        await ShouldFail(() => Tree.CopyTo(Copy), FileSystemError.AlreadyExists);
    }

    [Test]
    [Arguments(ExistingFileAction.Skip, "existing")]
    [Arguments(ExistingFileAction.Overwrite, "top")]
    public async Task CopyTo_can_merge(ExistingFileAction action, string expected)
    {
        await CreateTree();
        await Write(Copy.File("top.txt"), "existing", createParent: true);
        await Write(Copy.File("other"), "other");
        await Tree.CopyTo(Copy, new() { IfExists = action });
        (await Read(Copy.File("top.txt"))).Should().Be(expected);
        (await Read(Copy.File("other"))).Should().Be("other");
        (await Read(Copy.File("a/deep.txt"))).Should().Be("deep");
    }

    [Test]
    public async Task CopyTo_never_replaces_a_file_with_a_directory_or_the_opposite()
    {
        await CreateTree();
        var options = new DirectoryCopyOptions { IfExists = ExistingFileAction.Overwrite };
        await Write(Copy.File("a"), "file", createParent: true);
        await ShouldFail(() => Tree.CopyTo(Copy, options), FileSystemError.AlreadyExists);
        (await Read(Copy.File("a"))).Should().Be("file");

        await Temp.SubDirectory("other/top.txt").Create();
        await ShouldFail(() => Tree.CopyTo(Temp.SubDirectory("other"), options), FileSystemError.IsADirectory);
    }

    [Test]
    public async Task CopyTo_only_measures_if_asked()
    {
        await CreateTree();
        var log = new ProgressLog();
        var asked = new List<string>();
        await Tree.CopyTo(Copy, new()
        {
            Progress = log,
            Filter = entry =>
            {
                asked.Add(entry.Name);
                return true;
            },
        });
        asked.Should().OnlyHaveUniqueItems().And.HaveCount(4);
        log.Reports.Should().OnlyContain(r => r.TotalBytes == null && r.TotalFiles == null && r.Fraction == null);
        (log.Reports[^1].BytesCopied, log.Reports[^1].FilesCopied).Should().Be((7, 2));
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Moves_that_copy_only_measure_if_asked(bool measure)
    {
        await CreateTree();
        var log = new ProgressLog();
        await Tree.MoveTo(new InMemoryFileSystem().Root.SubDirectory("moved"), new MoveOptions { Progress = log, MeasureFirst = measure });
        log.Reports[^1].FilesCopied.Should().Be(2);
        log.Reports[^1].TotalFiles.Should().Be(measure ? 2 : null);
        log.Reports[^1].Fraction.Should().Be(measure ? 1 : null);
    }

    [Test]
    public async Task CopyTo_can_report_the_totals()
    {
        await CreateTree();
        var log = new ProgressLog();
        await Tree.CopyTo(Copy, new() { Progress = log, MeasureFirst = true });
        var last = log.Reports[^1];
        (last.BytesCopied, last.TotalBytes, last.FilesCopied, last.TotalFiles).Should().Be((7, 7, 2, 2));
        log.Reports.Should().OnlyContain(report => report.TotalBytes == 7 && report.TotalFiles == 2);
        log.Reports.Select(report => report.BytesCopied).Should().BeInAscendingOrder();
    }

    [Test]
    public async Task CopyTo_can_leave_something_out()
    {
        await CreateTree();
        var log = new ProgressLog();
        await Tree.CopyTo(Copy, new() { Filter = entry => entry.Name != "a", Progress = log, MeasureFirst = true });
        (await List(Copy)).Should().Equal("top.txt");
        log.Reports[^1].TotalBytes.Should().Be(3);
    }

    [Test]
    public async Task CopyTo_refuses_to_copy_a_directory_into_itself()
    {
        await CreateTree();
        await ShouldFail(() => Tree.CopyTo(Tree.SubDirectory("a/x/y")), FileSystemError.InsideItself);
        await ShouldFail(() => Tree.CopyTo(Tree), FileSystemError.InUse);
        await Temp.SubDirectory("link").CreateSymbolicLink("tree");
        await ShouldFail(() => Tree.CopyTo(Temp.SubDirectory("link/x")), FileSystemError.InsideItself);
        (await List(Tree)).Should().HaveCount(4);
        await Tree.CopyTo(Temp.SubDirectory("tree2")); // Only the name begins in the same way.
    }

    [Test]
    public async Task MoveTo_refuses_to_move_a_directory_into_itself()
    {
        await CreateTree();
        await ShouldFail(() => Tree.MoveTo(Tree.SubDirectory("a/x")), FileSystemError.InsideItself);
        (await List(Tree)).Should().HaveCount(4);
        await Tree.Invoking(tree => tree.MoveTo(Copy, new MoveOptions { Overwrite = true })).Should().ThrowAsync<ArgumentException>();
    }

    [Test]
    public async Task CopyTo_fails_without_a_source()
    {
        await ShouldFail(() => Tree.CopyTo(Copy), FileSystemError.NotFound);
        await Write(Temp.File("tree"), "x");
        await ShouldFail(() => Tree.CopyTo(Copy), FileSystemError.NotADirectory);
        (await Copy.Exists()).Should().BeFalse();
    }

    [Test]
    public async Task Links_are_copied_as_they_are()
    {
        await CreateTree();
        await Tree.File("to-file").CreateSymbolicLink("top.txt");
        await Tree.SubDirectory("to-dir").CreateSymbolicLink("a");
        await Tree.File("dangling").CreateSymbolicLink("missing");
        await Tree.CopyTo(Copy);
        (await Copy.File("to-file").GetLinkTarget()).Should().Be("top.txt");
        (await Copy.SubDirectory("to-dir").GetLinkTarget()).Should().Be("a");
        (await Copy.File("dangling").GetLinkTarget()).Should().Be("missing");
        (await Read(Copy.File("to-dir/deep.txt"))).Should().Be("deep");

        await Tree.CopyTo(Copy, new() { IfExists = ExistingFileAction.Overwrite });
        (await Copy.File("to-file").GetLinkTarget()).Should().Be("top.txt");
        await Tree.CopyTo(Temp.SubDirectory("none"), new() { Links = LinkCopyMode.Skip });
        (await List(Temp.SubDirectory("none"))).Should().HaveCount(4);
    }

    [Test]
    public async Task Links_can_be_followed()
    {
        await CreateTree();
        await Write(Temp.File("outside/file"), "outside", createParent: true);
        await Tree.SubDirectory("link").CreateSymbolicLink(Temp.SubDirectory("outside").Path);
        await Tree.CopyTo(Copy, new() { Links = LinkCopyMode.Follow });
        (await Copy.SubDirectory("link").GetLinkTarget()).Should().BeNull();
        (await Read(Copy.File("link/file"))).Should().Be("outside");
    }

    [Test]
    [Arguments("..")]
    [Arguments(".")]
    public async Task Following_links_always_ends(string target)
    {
        await CreateTree();
        await Tree.SubDirectory("a/loop").CreateSymbolicLink(target);
        var options = new DirectoryCopyOptions { Links = LinkCopyMode.Follow, Progress = new ProgressLog(), MeasureFirst = true };
        await ShouldFail(() => Tree.CopyTo(Copy, options), FileSystemError.InsideItself);
        await Tree.CopyTo(Temp.SubDirectory("rest"), options with { OnError = (_, _) => true });
        (await List(Temp.SubDirectory("rest"))).Should().HaveCount(4);
    }

    [Test]
    public async Task A_link_to_where_the_copy_goes_does_not_repeat_it_forever()
    {
        await CreateTree();
        await Temp.SubDirectory("target").Create();
        await Tree.SubDirectory("link").CreateSymbolicLink(Temp.SubDirectory("target").Path);
        var options = new DirectoryCopyOptions { Links = LinkCopyMode.Follow, OnError = (_, _) => true };
        await Tree.CopyTo(Temp.SubDirectory("target/copy"), options);
        (await List(Temp.SubDirectory("target"))).Should().HaveCountLessThan(12);
    }

    [Test]
    public async Task Links_at_the_destination_are_not_followed()
    {
        await CreateTree();
        await Write(Temp.File("outside/file"), "outside", createParent: true);
        await Copy.Create();
        await Copy.File("top.txt").CreateSymbolicLink(Temp.File("outside/file").Path);
        await Copy.SubDirectory("a").CreateSymbolicLink(Temp.SubDirectory("outside").Path);
        var errors = new List<string>();
        await Tree.CopyTo(Copy, new()
        {
            IfExists = ExistingFileAction.Overwrite,
            OnError = (entry, error) =>
            {
                errors.Add($"{entry.Name} {error.Error}");
                return true;
            },
        });
        errors.Should().Equal("a AlreadyExists");
        (await Read(Copy.File("top.txt"))).Should().Be("top");
        (await Read(Temp.File("outside/file"))).Should().Be("outside");
        (await List(Temp.SubDirectory("outside"))).Should().Equal("file");
    }

    [Test]
    public async Task OnError_is_asked_once_and_can_stop_the_copy()
    {
        await CreateTree();
        await Tree.File("a/dangling").CreateSymbolicLink("missing");
        var asked = new List<string>();
        var options = new DirectoryCopyOptions
        {
            Links = LinkCopyMode.Follow,
            OnError = (entry, _) =>
            {
                asked.Add(entry.Name);
                return false;
            },
        };
        await ShouldFail(() => Tree.CopyTo(Copy, options), FileSystemError.NotFound);
        asked.Should().Equal("dangling");
    }

    [Test]
    public async Task Other_filesystems_can_be_the_destination()
    {
        await CreateTree();
        await Tree.File("link").CreateSymbolicLink("top.txt");
        var other = new InMemoryFileSystem().Root;
        await Tree.CopyTo(other.SubDirectory("copy"));
        (await List(other.SubDirectory("copy"))).Should().Equal(await List(Tree));

        await ShouldFail(
            () => Tree.MoveTo(other.SubDirectory("moved"), new MoveOptions { AllowCopy = false }), FileSystemError.DifferentVolume);
        await ShouldFail(() => Tree.MoveTo(other.SubDirectory("copy")), FileSystemError.AlreadyExists);
        await ShouldFail(() => Tree.MoveTo(other.SubDirectory("missing/moved")), FileSystemError.NotFound);
        await Tree.MoveTo(other.SubDirectory("moved"));
        (await Tree.Exists()).Should().BeFalse();
        (await List(other.SubDirectory("moved"))).Should().Equal(await List(other.SubDirectory("copy")));
        (await List(other)).Should().NotContain(name => name.EndsWith(".tmp"));
    }

    [Test]
    public async Task DeleteContent_keeps_the_directory()
    {
        await ShouldFail(() => Tree.IsEmpty(), FileSystemError.NotFound);
        await CreateTree();
        await Temp.SubDirectory("kept/x").Create();
        await Tree.SubDirectory("link").CreateSymbolicLink(Temp.SubDirectory("kept").Path);
        (await Tree.IsEmpty()).Should().BeFalse();
        await Tree.DeleteContent();
        (await Tree.IsEmpty()).Should().BeTrue();
        (await Temp.SubDirectory("kept/x").Exists()).Should().BeTrue();
    }
}
