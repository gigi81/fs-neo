using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

public class InMemoryTests
{
    [Test]
    public async Task Instances_are_independent()
    {
        var first = new InMemoryFileSystem();
        await first.FileFromPath("/file").Create();
        (await new InMemoryFileSystem().FileFromPath("/file").Exists()).Should().BeFalse();
    }

    [Test]
    public async Task Operations_complete_synchronously()
    {
        var file = new InMemoryFileSystem().FileFromPath("/file");
        file.Create().IsCompletedSuccessfully.Should().BeTrue();
        var opening = file.OpenReadWrite();
        opening.IsCompletedSuccessfully.Should().BeTrue();
        await using var stream = await opening;
        stream.WriteAsync(new byte[10]).IsCompletedSuccessfully.Should().BeTrue();
        stream.Position = 0;
        stream.ReadAsync(new byte[10]).IsCompletedSuccessfully.Should().BeTrue();
        file.Size().IsCompletedSuccessfully.Should().BeTrue();
    }

    [Test]
    public async Task Names_are_case_sensitive_and_paths_start_from_the_root()
    {
        var fileSystem = new InMemoryFileSystem();
        await fileSystem.FileFromPath("a").Create();
        await fileSystem.FileFromPath("/A").Create();
        (await fileSystem.Root.GetFiles().Select(f => f.Path).ToListAsync()).Should().BeEquivalentTo("/a", "/A");
    }

    [Test]
    public async Task Files_can_be_copied_and_moved_to_another_filesystem()
    {
        var source = new InMemoryFileSystem().FileFromPath("/file");
        await using (var stream = await source.OpenWrite())
        {
            await stream.WriteAsync("content"u8.ToArray());
        }

        var time = new DateTimeOffset(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await source.SetTimes(time);
        var other = new InMemoryFileSystem();
        await source.CopyTo(other.FileFromPath("/copy"));
        (await other.FileFromPath("/copy").GetInfo()).LastModified.Should().Be(time);
        await source.MoveTo(other.FileFromPath("/moved"));
        (await source.Exists()).Should().BeFalse();
        (await other.FileFromPath("/copy").Size()).Should().Be(7);
        (await other.FileFromPath("/moved").Size()).Should().Be(7);
        await other.Root.SubDirectory("dir").Create();
        var third = new InMemoryFileSystem().Root;
        await other.Root.SubDirectory("dir").MoveTo(third.SubDirectory("dir"));
        (await third.SubDirectory("dir").Exists()).Should().BeTrue();
        (await other.Root.SubDirectory("dir").Exists()).Should().BeFalse();
    }

    [Test]
    public async Task A_directory_cannot_be_moved_inside_itself()
    {
        var directory = new InMemoryFileSystem().DirectoryFromPath("/a");
        await directory.SubDirectory("b").Create();
        await directory.Awaiting(d => d.MoveTo(d.SubDirectory("b").SubDirectory("c"))).Should().ThrowAsync<FileSystemException>();
        (await directory.SubDirectory("b").Exists()).Should().BeTrue();
    }
}
