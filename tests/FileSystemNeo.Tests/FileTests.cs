using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

[Arguments(FileSystemKind.Native)]
[Arguments(FileSystemKind.InMemory)]
[Arguments(FileSystemKind.Overlay)]
public class FileTests(FileSystemKind kind) : FileSystemTest(kind)
{
    private IFile File => Temp.File("file.txt");

    [Test]
    public async Task Create_makes_an_empty_file()
    {
        (await File.Exists()).Should().BeFalse();
        await File.Create();
        (await File.Exists()).Should().BeTrue();
        (await File.Size()).Should().Be(0);
    }

    [Test]
    public async Task Create_discards_the_content_unless_told_otherwise()
    {
        await Write(File, "content");
        await ShouldFail(() => File.Create(overwrite: false), FileSystemError.AlreadyExists);
        (await Read(File)).Should().Be("content");
        await File.Create();
        (await File.Size()).Should().Be(0);
    }

    [Test]
    public async Task Missing_files_are_reported()
    {
        await ShouldFail(() => File.OpenRead(), FileSystemError.NotFound);
        await ShouldFail(() => Temp.SubDirectory("missing").File("a").Delete(), FileSystemError.NotFound);
        await ShouldFail(() => File.Size().AsTask(), FileSystemError.NotFound);
        await ShouldFail(() => File.GetInfo().AsTask(), FileSystemError.NotFound);
        await ShouldFail(() => File.CopyTo(Temp.File("b")), FileSystemError.NotFound);
        await ShouldFail(() => File.MoveTo(Temp.File("b")), FileSystemError.NotFound);
        (await Temp.File("b").Exists()).Should().BeFalse();
    }

    [Test]
    public async Task Errors_carry_the_details()
    {
        var error = (await FluentActions.Awaiting(() => File.OpenRead()).Should().ThrowAsync<FileSystemException>()).Which;
        error.Path.Should().Be(File.Path);
        error.NativeErrorCode.Should().Be(FileSystem is OsFileSystem ? 2 : 0); // Both ENOENT and ERROR_FILE_NOT_FOUND.
        error.Message.Should().Contain(File.Path);
    }

    [Test]
    public async Task Directories_are_not_files()
    {
        await Temp.SubDirectory("dir").Create();
        var file = Temp.File("dir");
        (await file.Exists()).Should().BeFalse();
        await ShouldFail(() => file.OpenRead(), FileSystemError.IsADirectory);
        await ShouldFail(() => file.OpenWrite(), FileSystemError.IsADirectory);
        await ShouldFail(() => file.Delete(), FileSystemError.IsADirectory);
        await ShouldFail(() => file.Size().AsTask(), FileSystemError.IsADirectory);
        await ShouldFail(() => file.MoveTo(File), FileSystemError.IsADirectory);
        await ShouldFail(() => file.CopyTo(File), FileSystemError.IsADirectory);
        (await Temp.SubDirectory("dir").Exists()).Should().BeTrue();
    }

    [Test]
    public async Task A_file_inside_a_file_does_not_exist()
    {
        await File.Create();
        (await Temp.SubDirectory(File.Name).File("child").Exists()).Should().BeFalse();
    }

    [Test]
    public async Task Delete_removes_the_file()
    {
        await File.Create();
        await File.Delete();
        (await File.Exists()).Should().BeFalse();
    }

    [Test]
    public async Task Delete_does_nothing_if_the_file_is_missing()
    {
        await File.Delete();
        (await File.Exists()).Should().BeFalse();
    }

    [Test]
    public async Task GetInfo_returns_the_metadata()
    {
        await Write(File, "12345");
        var info = await File.GetInfo();
        info.Type.Should().Be(FileSystemEntryType.File);
        info.IsSymbolicLink.Should().BeFalse();
        info.Size.Should().Be(5);
        info.LastModified.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
        info.LastAccessed.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
        info.Created?.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Test]
    [Arguments("spaces and (symbols) ' & #")]
    [Arguments("日本語 😀")]
    [Arguments("-rf")]
    public async Task Unusual_names_work(string name)
    {
        await Write(Temp.File(name), "x");
        (await Temp.GetFiles().ToListAsync()).Should().ContainSingle().Which.Name.Normalize().Should().Be(name.Normalize());
        (await Read(Temp.File(name))).Should().Be("x");
    }

    [Test]
    public async Task CopyTo_copies_the_content()
    {
        // More than one buffer, and not a multiple of it.
        var content = new byte[1_000_003];
        new Random(1).NextBytes(content);
        await using (var stream = await File.OpenWrite())
        {
            await stream.WriteAsync(content);
        }

        await File.CopyTo(Temp.File("copy"));
        await using var copy = await Temp.File("copy").OpenRead();
        (await ReadAll(copy)).AsSpan().SequenceEqual(content).Should().BeTrue();
        (await File.Size()).Should().Be(content.Length);
    }

    [Test]
    public async Task CopyTo_keeps_the_time_of_the_last_change()
    {
        await Write(File, "content");
        await Task.Delay(50);
        await File.CopyTo(Temp.File("copy"));
        (await Temp.File("copy").GetInfo()).LastModified.Should().Be((await File.GetInfo()).LastModified);
    }

    [Test]
    public async Task CopyTo_makes_an_independent_file()
    {
        await Write(File, "content");
        await File.CopyTo(Temp.File("copy"));
        await using (var stream = await File.OpenWrite())
        {
            await stream.WriteAsync("C"u8.ToArray());
        }

        await File.CopyTo(Temp.File("second"));
        await File.Delete();
        (await Read(Temp.File("copy"))).Should().Be("content");
        (await Read(Temp.File("second"))).Should().Be("Content");
    }

    [Test]
    public async Task CopyTo_only_overwrites_if_asked()
    {
        var copy = Temp.File("copy");
        await Write(File, "new");
        await Write(copy, "old, and longer");
        await ShouldFail(() => File.CopyTo(copy), FileSystemError.AlreadyExists);
        (await Read(copy)).Should().Be("old, and longer");
        await File.CopyTo(copy, overwrite: true);
        (await Read(copy)).Should().Be("new");
    }

    [Test]
    public async Task CopyTo_itself_does_not_lose_the_content()
    {
        await Write(File, "content");
        await ShouldFail(() => File.CopyTo(File, overwrite: true), FileSystemError.InUse);
        (await Read(File)).Should().Be("content");
    }

    [Test]
    public async Task MoveTo_moves_the_file()
    {
        await Write(File, "content");
        await File.MoveTo(Temp.File("moved"));
        (await File.Exists()).Should().BeFalse();
        (await Read(Temp.File("moved"))).Should().Be("content");
    }

    [Test]
    public async Task MoveTo_itself_does_nothing()
    {
        await Write(File, "content");
        await File.MoveTo(File);
        await File.MoveTo(File, overwrite: true);
        (await Read(File)).Should().Be("content");
    }

    [Test]
    public async Task MoveTo_only_overwrites_if_asked()
    {
        var destination = Temp.File("destination");
        await Write(File, "new");
        await Write(destination, "old");
        await ShouldFail(() => File.MoveTo(destination), FileSystemError.AlreadyExists);
        (await Read(destination)).Should().Be("old");
        (await Read(File)).Should().Be("new");
        await File.MoveTo(destination, overwrite: true);
        (await Read(destination)).Should().Be("new");
        (await File.Exists()).Should().BeFalse();
    }

    [Test]
    public async Task MoveTo_never_replaces_a_directory()
    {
        var parent = Temp.SubDirectory("dir");
        await parent.Create();
        await Write(parent.File("inside"), "content");
        await Write(File, "content");
        await ShouldFail(() => File.MoveTo(Temp.File("dir"), overwrite: true), FileSystemError.IsADirectory);
        await ShouldFail(() => parent.File("inside").MoveTo(Temp.File("dir"), overwrite: true), FileSystemError.IsADirectory);
        (await Read(parent.File("inside"))).Should().Be("content");
    }

    [Test]
    public async Task MoveTo_can_change_the_case_of_the_name()
    {
        await Write(File, "content");
        await File.MoveTo(Temp.File("FILE.txt"));
        (await Temp.GetFiles().ToListAsync()).Should().ContainSingle().Which.Name.Should().Be("FILE.txt");
    }

    [Test]
    public async Task Cancelled_operations_do_nothing()
    {
        var cancelled = new CancellationToken(canceled: true);
        await FluentActions.Awaiting(() => File.Create(cancellationToken: cancelled)).Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Awaiting(() => File.OpenWrite(cancellationToken: cancelled)).Should().ThrowAsync<OperationCanceledException>();
        (await File.Exists()).Should().BeFalse();
        await FluentActions.Awaiting(() => File.Exists(cancelled).AsTask()).Should().ThrowAsync<OperationCanceledException>();
    }
}
