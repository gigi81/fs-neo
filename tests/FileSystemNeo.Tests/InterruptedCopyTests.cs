using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

/// <summary>What is left when something goes wrong in the middle.</summary>
public class InterruptedCopyTests() : FileSystemTest(FileSystemKind.Native)
{
    private const int Size = 40 * 1024 * 1024; // More than the OS copies before telling.

    private IFile Source => Temp.File("source");

    private IFile Existing => Temp.File("existing");

    private static ProgressLog Failing { get; } = new(_ => throw new InvalidOperationException("Enough."));

    [Test]
    public async Task A_new_file_is_removed()
    {
        await Source.WriteAllBytes(new byte[Size]);
        await Interrupt(() => Source.CopyTo(Temp.File("copy"), new FileCopyOptions { Progress = Failing }));
        await Interrupt(() => Source.CopyTo(Temp.File("copy"), new FileCopyOptions { Progress = Failing, Atomic = true }));
        (await Temp.GetEntries().Select(e => e.Name).ToListAsync()).Should().BeEquivalentTo("source");
    }

    [Test]
    public async Task An_atomic_copy_keeps_the_existing_file()
    {
        await Source.WriteAllBytes(new byte[Size]);
        await Write(Existing, "precious");
        await Interrupt(() => Source.CopyTo(
            Existing, new FileCopyOptions { Progress = Failing, Atomic = true, IfExists = ExistingFileAction.Overwrite }));
        (await Read(Existing)).Should().Be("precious");
        (await Temp.GetEntries().CountAsync()).Should().Be(2);
    }

    [Test]
    public async Task Cancellation_stops_the_copy()
    {
        await Source.WriteAllBytes(new byte[Size]);
        using var cancellation = new CancellationTokenSource();
        var log = new ProgressLog(_ => cancellation.Cancel());
        await FluentActions.Awaiting(() => Source.CopyTo(Temp.File("copy"), new FileCopyOptions { Progress = log }, cancellation.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        (await Temp.File("copy").Exists()).Should().BeFalse();
    }

    [Test]
    public async Task A_new_file_is_removed_from_other_filesystems()
    {
        var other = new InMemoryFileSystem().Root;
        await Source.WriteAllBytes(new byte[Size]);
        await Interrupt(() => Source.CopyTo(other.File("copy"), new FileCopyOptions { Progress = Failing }));
        await Interrupt(() => Source.MoveTo(other.File("copy"), new MoveOptions { Progress = Failing }));
        (await other.IsEmpty()).Should().BeTrue();
        (await Source.Size()).Should().Be(Size);

        await Write(other.File("existing"), "precious");
        await Interrupt(() => Source.MoveTo(other.File("existing"), new MoveOptions { Progress = Failing, Overwrite = true }));
        (await Read(other.File("existing"))).Should().Be("precious");
    }

    [Test]
    public async Task A_directory_keeps_what_was_copied_before()
    {
        for (var i = 0; i < 3; i++)
        {
            await Write(Temp.File($"tree/{i}"), "x", createParent: true);
        }

        var log = new ProgressLog(report =>
        {
            if (report.FilesCopied == 2)
            {
                throw new InvalidOperationException("Enough.");
            }
        });
        var copy = Temp.SubDirectory("copy");
        await Interrupt(() => Temp.SubDirectory("tree").CopyTo(copy, new() { Progress = log }));
        (await copy.GetFiles().CountAsync()).Should().Be(2);
        await Temp.SubDirectory("tree").CopyTo(copy, new() { IfExists = ExistingFileAction.Skip });
        (await copy.GetFiles().CountAsync()).Should().Be(3);
    }

    private static async Task Interrupt(Func<Task> action) => await action.Should().ThrowAsync<InvalidOperationException>();
}
