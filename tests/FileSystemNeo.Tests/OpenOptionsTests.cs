using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

[Arguments(FileSystemKind.Native)]
[Arguments(FileSystemKind.InMemory)]
[Arguments(FileSystemKind.Overlay)]
public class OpenOptionsTests(FileSystemKind kind) : FileSystemTest(kind)
{
    private static readonly FileOpenOptions ToWrite = new() { Mode = FileOpenMode.OpenOrCreate, Access = FileOpenAccess.Write };

    private IFile File => Temp.File("file");

    [Test]
    [Arguments(FileOpenMode.Open, false, "content")]
    [Arguments(FileOpenMode.OpenOrCreate, true, "content")]
    [Arguments(FileOpenMode.Create, true, "")]
    [Arguments(FileOpenMode.CreateNew, true, null)]
    [Arguments(FileOpenMode.Truncate, false, "")]
    [Arguments(FileOpenMode.Append, true, "content")]
    public async Task Modes_do_what_they_say(FileOpenMode mode, bool creates, string? kept)
    {
        var options = ToWrite with { Mode = mode };
        if (creates)
        {
            await (await File.Open(options)).DisposeAsync();
            (await File.Size()).Should().Be(0);
        }
        else
        {
            await ShouldFail(() => File.Open(options), FileSystemError.NotFound);
            (await File.Exists()).Should().BeFalse();
        }

        await File.WriteAllText("content");
        if (kept is null)
        {
            await ShouldFail(() => File.Open(options), FileSystemError.AlreadyExists);
            kept = "content";
        }
        else
        {
            await (await File.Open(options)).DisposeAsync();
        }

        (await File.ReadAllText()).Should().Be(kept);
    }

    [Test]
    public async Task Only_one_of_many_can_create_a_file()
    {
        var attempts = Enumerable.Range(0, 20).Select(async _ =>
        {
            try
            {
                await (await File.Open(ToWrite with { Mode = FileOpenMode.CreateNew, Sharing = FileSharing.ReadWrite })).DisposeAsync();
                return 1;
            }
            catch (FileSystemException e) when (e.Error == FileSystemError.AlreadyExists)
            {
                return 0;
            }
        });
        (await Task.WhenAll(attempts)).Sum().Should().Be(1);
    }

    [Test]
    public async Task Combinations_without_sense_are_refused()
    {
        FileOpenOptions[] invalid =
        [
            new() { Mode = FileOpenMode.Create },
            new() { Mode = FileOpenMode.Truncate },
            new() { Mode = FileOpenMode.Append, Access = FileOpenAccess.ReadWrite },
            new() { Mode = (FileOpenMode)10 },
            new() { Access = 0 },
            new() { Sharing = (FileSharing)8 },
            new() { BufferSize = -1 },
            ToWrite with { PreallocationSize = 10 },
        ];
        foreach (var options in invalid)
        {
            File.Invoking(f => { _ = f.Open(options); }).Should().Throw<ArgumentException>(options.ToString());
        }

        File.Invoking(f => { _ = f.OpenRandomAccess(ToWrite with { Mode = FileOpenMode.Append }); }).Should().Throw<ArgumentException>();
        (await File.Exists()).Should().BeFalse();
    }

    [Test]
    public async Task Sharing_decides_who_else_can_open_the_file()
    {
        await File.Create();
        await using (await File.Open(new() { Sharing = FileSharing.None }))
        {
            await ShouldFail(() => File.OpenRead(), FileSystemError.InUse);
        }

        await using (await File.Open(ToWrite with { Sharing = FileSharing.ReadWrite }))
        await using (await File.Open(ToWrite with { Sharing = FileSharing.ReadWrite }))
        await using (await File.Open(new() { Sharing = FileSharing.ReadWrite }))
        {
            await ShouldFail(() => File.OpenWrite(), FileSystemError.InUse);
        }
    }

    [Test]
    public async Task Buffer_delays_the_writes()
    {
        await using var stream = await File.Open(ToWrite with { Mode = FileOpenMode.Create, BufferSize = 100 });
        await stream.WriteAsync(new byte[60]);
        (await File.Size()).Should().Be(0);
        await stream.FlushAsync();
        (await File.Size()).Should().Be(60);
        await stream.WriteAsync(new byte[10]);
        stream.Position = 0;
        await stream.WriteAsync(new byte[1]);
        await stream.DisposeAsync();
        (await File.Size()).Should().Be(70);
    }

    [Test]
    public async Task Preallocated_space_does_not_change_the_length()
    {
        await using (var stream = await File.Open(ToWrite with { Mode = FileOpenMode.CreateNew, PreallocationSize = 1_000_000 }))
        {
            stream.Length.Should().Be(0);
            await stream.WriteAsync(new byte[10]);
        }

        (await File.Size()).Should().Be(10);
    }

    [Test]
    [ExcludeOn(TUnit.Core.Enums.OS.Windows)]
    public async Task New_files_have_the_permissions_asked_for()
    {
        const UnixPermissions Permissions = UnixPermissions.UserRead | UnixPermissions.UserWrite | UnixPermissions.UserExecute;
        await (await File.Open(ToWrite with { CreatePermissions = Permissions })).DisposeAsync();
        (await File.GetInfo()).Permissions.Should().Be(Permissions);
    }

    [Test]
    public async Task Random_access_works_in_parallel()
    {
        const int Blocks = 64;
        const int BlockSize = 10_000;
        await using (var file = await File.OpenRandomAccess(new() { Mode = FileOpenMode.CreateNew, Access = FileOpenAccess.ReadWrite }))
        {
            await Task.WhenAll(Enumerable.Range(0, Blocks).Reverse().Select(async i =>
                await file.Write(Enumerable.Repeat((byte)i, BlockSize).ToArray(), i * BlockSize)));
            (await file.GetLength()).Should().Be(Blocks * BlockSize);
            await file.SetLength((Blocks * BlockSize) + 5);
        }

        await using var reader = await File.OpenRandomAccess();
        await Task.WhenAll(Enumerable.Range(0, Blocks * 4).Select(async i =>
        {
            var buffer = new byte[BlockSize];
            (await reader.Read(buffer, i % Blocks * BlockSize)).Should().Be(BlockSize);
            buffer.Should().OnlyContain(value => value == i % Blocks);
        }));
        (await reader.Read(new byte[10], Blocks * BlockSize)).Should().Be(5);
        (await reader.Read(new byte[10], (Blocks * BlockSize) + 5)).Should().Be(0);
    }

    [Test]
    public async Task Random_access_respects_how_the_file_was_opened()
    {
        await File.Create();
        var file = await File.OpenRandomAccess();
        await file.Awaiting(f => f.Write(new byte[1], 0).AsTask()).Should().ThrowAsync<NotSupportedException>();
        await file.Awaiting(f => f.Read(new byte[1], -1).AsTask()).Should().ThrowAsync<ArgumentOutOfRangeException>();
        await file.DisposeAsync();
        await file.DisposeAsync();
        await file.Awaiting(f => f.Read(new byte[1], 0).AsTask()).Should().ThrowAsync<ObjectDisposedException>();

        await using var writer = await File.OpenRandomAccess(ToWrite);
        await writer.Awaiting(f => f.Read(new byte[1], 0).AsTask()).Should().ThrowAsync<NotSupportedException>();
    }
}
