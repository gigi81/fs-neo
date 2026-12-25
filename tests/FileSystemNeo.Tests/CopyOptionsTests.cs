using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

/// <summary>Copies of single files, beyond the simplest ones, and what is replaced at once.</summary>
[Arguments(FileSystemKind.Native)]
[Arguments(FileSystemKind.InMemory)]
[Arguments(FileSystemKind.Overlay)]
public class CopyOptionsTests(FileSystemKind kind) : FileSystemTest(kind)
{
    private static readonly DateTimeOffset Old = new(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private IFile File => Temp.File("file");

    private IFile Copy => Temp.File("copy");

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task IfExists_decides_what_happens(bool atomic)
    {
        var options = new FileCopyOptions { Atomic = atomic };
        await Write(File, "new");
        await File.CopyTo(Copy, options);
        (await Read(Copy)).Should().Be("new");

        await Write(Copy, "existing");
        await ShouldFail(() => File.CopyTo(Copy, options), FileSystemError.AlreadyExists);
        await File.CopyTo(Copy, options with { IfExists = ExistingFileAction.Skip });
        (await Read(Copy)).Should().Be("existing");
        await File.CopyTo(Copy, options with { IfExists = ExistingFileAction.Overwrite });
        (await Read(Copy)).Should().Be("new");
        (await Temp.GetEntries().CountAsync()).Should().Be(2);
    }

    [Test]
    public async Task OverwriteOlder_compares_the_times()
    {
        var options = new FileCopyOptions { IfExists = ExistingFileAction.OverwriteOlder };
        await Write(File, "first");
        await File.CopyTo(Copy, options);
        (await Read(Copy)).Should().Be("first");

        await Write(File, "second");
        await Copy.SetTimes(Old);
        await File.CopyTo(Copy, options);
        (await Read(Copy)).Should().Be("second");

        await Write(File, "third");
        await File.SetTimes(Old);
        await File.CopyTo(Copy, options);
        (await Read(Copy)).Should().Be("second");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Skip_does_not_hide_other_problems(bool atomic)
    {
        var options = new FileCopyOptions { IfExists = ExistingFileAction.Skip, Atomic = atomic };
        await Temp.SubDirectory("copy").Create();
        await ShouldFail(() => File.CopyTo(Temp.File("other"), options), FileSystemError.NotFound);
        await Write(File, "x");
        await FluentActions.Awaiting(() => File.CopyTo(Copy, options)).Should().ThrowAsync<FileSystemException>();
        await ShouldFail(() => File.CopyTo(Temp.File("missing/copy"), options), FileSystemError.NotFound);
    }

    [Test]
    public async Task Atomic_copies_never_lose_the_source()
    {
        await Write(File, "content");
        var options = new FileCopyOptions { IfExists = ExistingFileAction.Overwrite, Atomic = true };
        await ShouldFail(() => File.CopyTo(File, options), FileSystemError.InUse);
        (await Read(File)).Should().Be("content");
    }

    [Test]
    public async Task Progress_ends_with_everything()
    {
        var log = new ProgressLog();
        await File.WriteAllBytes(new byte[1_000_000]);
        await File.CopyTo(Copy, new FileCopyOptions { Progress = log });
        log.Reports.Select(report => report.BytesCopied).Should().BeInAscendingOrder();
        log.Reports[^1].Should().Be(new CopyProgress(File, 1_000_000, 1_000_000, 1, 1) with { Entry = log.Reports[^1].Entry });
        log.Reports[^1].Entry.Path.Should().Be(File.Path);
        log.Reports[^1].Fraction.Should().Be(1);
        log.Reports.Count(report => report.FilesCopied == 1).Should().Be(1);
    }

    [Test]
    [Arguments("old, and longer")]
    [Arguments(null)]
    public async Task Atomic_writes_replace_the_whole_content(string? before)
    {
        if (before is not null)
        {
            await Write(File, before);
        }

        await File.WriteAllTextAtomic("new");
        (await Read(File)).Should().Be("new");
        (await Temp.GetEntries().CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task Failed_atomic_writes_leave_nothing()
    {
        await Temp.SubDirectory("file").Create();
        await ShouldFail(() => File.WriteAllTextAtomic("new"), FileSystemError.IsADirectory);
        await ShouldFail(() => Temp.File("missing/file").WriteAllTextAtomic("new"), FileSystemError.NotFound);
        (await Temp.GetEntries().CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task Flush_takes_a_writable_file()
    {
        await Write(File, "x");
        await using (var file = await File.OpenRandomAccess(new() { Access = FileOpenAccess.ReadWrite }))
        {
            await file.Write("y"u8.ToArray(), 0);
            await file.Flush();
        }

        await using var readOnly = await File.OpenRandomAccess();
        await FluentActions.Awaiting(() => readOnly.Flush()).Should().ThrowAsync<NotSupportedException>();
        (await Read(File)).Should().Be("y");
    }
}
