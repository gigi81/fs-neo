using FileSystemNeo.Abstractions;
using FileSystemNeo.Entries;

namespace FileSystemNeo.Tests;

[Arguments(FileSystemKind.Native)]
[Arguments(FileSystemKind.InMemory)]
[Arguments(FileSystemKind.Overlay)]
public class ListingTests(FileSystemKind kind) : FileSystemTest(kind)
{
    private static readonly ListOptions Recursive = new() { Recursive = true };

    [Before(Test)]
    public async Task CreateFiles()
    {
        foreach (var path in new[] { "a.txt", "b.TXT", "noext", "dir/c.txt", "dir/sub/d.txt", "dir/sub/e.md" })
        {
            await Write(Temp.File(path), path, createParent: true);
        }
    }

    [Test]
    public async Task Subdirectories_are_listed_only_if_asked()
    {
        (await List(new())).Should().BeEquivalentTo("a.txt", "b.TXT", "noext", "dir");
        (await List(Recursive)).Should().BeEquivalentTo(
            "a.txt", "b.TXT", "noext", "dir", "dir/c.txt", "dir/sub", "dir/sub/d.txt", "dir/sub/e.md");
        (await List(Recursive with { MaxDepth = 1 })).Should().BeEquivalentTo(
            "a.txt", "b.TXT", "noext", "dir", "dir/c.txt", "dir/sub");
        (await List(Recursive with { MaxDepth = 0 })).Should().BeEquivalentTo("a.txt", "b.TXT", "noext", "dir");
    }

    [Test]
    public async Task Names_are_filtered_at_every_level()
    {
        (await List(Recursive with { Pattern = "*.txt", CaseSensitive = true }))
            .Should().BeEquivalentTo("a.txt", "dir/c.txt", "dir/sub/d.txt");
        (await List(Recursive with { Pattern = "?.txt", CaseSensitive = false }))
            .Should().BeEquivalentTo("a.txt", "b.TXT", "dir/c.txt", "dir/sub/d.txt");
        var byDefault = await List(new ListOptions { Pattern = "*.txt" });
        byDefault.Contains("b.TXT").Should().Be(FileSystem.NameComparer.Equals("a", "A"));
    }

    [Test]
    public async Task Files_and_directories_can_be_listed_separately()
    {
        (await Temp.GetFiles(Recursive).CountAsync()).Should().Be(6);
        (await Temp.GetDirectories(Recursive).Select(d => d.Name).ToListAsync()).Should().BeEquivalentTo("dir", "sub");
    }

    [Test]
    public async Task A_walk_can_stop_and_continue_without_losing_entries()
    {
        using var walker = new DirectoryWalker(FileSystem, Temp.Path, Recursive);
        var names = new List<string>();
        while (true)
        {
            // A deadline that has already passed.
            walker.TryRead(out _, default, deadline: 0).Should().BeFalse();
            if (!walker.TryRead(out var entry, default))
            {
                break;
            }

            walker.IsFinished.Should().BeFalse();
            names.Add(FileSystem.GetName(entry.Path));
        }

        walker.IsFinished.Should().BeTrue();
        names.Should().BeEquivalentTo("a.txt", "b.TXT", "noext", "dir", "c.txt", "sub", "d.txt", "e.md");
    }

    [Test]
    public async Task Links_are_followed_but_never_forever()
    {
        await Temp.SubDirectory("dir/sub/up").CreateSymbolicLink("..");
        await Temp.SubDirectory("dir/sub/top").CreateSymbolicLink(Temp.Parent!.Path);
        await Temp.SubDirectory("link").CreateSymbolicLink("dir/sub");
        var paths = await List(Recursive);
        paths.Should().OnlyHaveUniqueItems();
        paths.Should().Contain(["dir/sub/up", "dir/sub/top", "link/d.txt", "link/up", "link/up/c.txt"]);
        paths.Should().NotContain(path => path.StartsWith("dir/sub/up/") || path.StartsWith("dir/sub/top/"));
        (await List(Recursive with { FollowLinks = false })).Should().Contain("link").And.NotContain("link/d.txt");
    }

    [Test]
    public async Task Metadata_comes_with_the_entries()
    {
        await Temp.File("dangling").CreateSymbolicLink("nowhere");
        await Temp.File("link").CreateSymbolicLink("a.txt");
        var entries = await Temp.GetEntriesWithInfo(Recursive).ToListAsync();
        entries.Should().HaveCount(10);
        foreach (var (entry, info) in entries)
        {
            (info.Type == FileSystemEntryType.Directory).Should().Be(entry is IDirectory, entry.Path);
            if (entry.Name == "dangling")
            {
                info.IsSymbolicLink.Should().BeTrue();
                info.Type.Should().Be(FileSystemEntryType.Other);
            }
            else
            {
                // Reading a directory can update the time of its last access.
                info.Should().Be(await entry.GetInfo() with { LastAccessed = info.LastAccessed }, entry.Path);
            }
        }
    }

    [Test]
    public async Task Many_entries_are_all_returned()
    {
        var directory = Temp.SubDirectory("many");
        await directory.Create();
        for (var i = 0; i < 300; i++)
        {
            await directory.File($"{i}.{(i % 2 == 0 ? "even" : "odd")}").Create();
        }

        (await directory.GetFiles().CountAsync()).Should().Be(300);
        (await directory.GetFiles(new ListOptions { Pattern = "*.odd" }).CountAsync()).Should().Be(150);
        (await directory.GetEntriesWithInfo().CountAsync()).Should().Be(300);
    }

    [Test]
    public async Task Invalid_options_and_missing_directories_are_reported()
    {
        Temp.Invoking(t => t.GetFiles(new ListOptions { MaxDepth = -1 })).Should().Throw<ArgumentException>();
        Temp.Invoking(t => t.GetFiles(new ListOptions { Pattern = null! })).Should().Throw<ArgumentException>();
        await ShouldFail(
            async () => await Temp.SubDirectory("missing").GetFiles(Recursive with { IgnoreInaccessible = true }).CountAsync(),
            FileSystemError.NotFound);
    }

    private async Task<List<string>> List(ListOptions options) =>
        await Temp.GetEntries(options).Select(entry => Temp.GetRelativePath(entry).Replace('\\', '/')).ToListAsync();
}
