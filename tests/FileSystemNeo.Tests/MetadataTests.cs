using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

[Arguments(FileSystemKind.Native)]
[Arguments(FileSystemKind.InMemory)]
[Arguments(FileSystemKind.Overlay)]
public class MetadataTests(FileSystemKind kind) : FileSystemTest(kind)
{
    private const UnixPermissions OwnerOnly = UnixPermissions.UserRead | UnixPermissions.UserWrite;

    private static readonly DateTimeOffset Past = new(2001, 2, 3, 4, 5, 6, TimeSpan.FromHours(3));

    private IFile File => Temp.File("file");

    [Test]
    public async Task Times_can_be_changed_one_at_a_time()
    {
        await File.Create();
        var original = await File.GetInfo();

        await File.SetTimes(lastModified: Past);
        var modified = await File.GetInfo();
        modified.LastModified.Should().Be(Past);
        modified.LastAccessed.Should().Be(original.LastAccessed);
        modified.Created.Should().Be(original.Created);

        await File.SetTimes(lastAccessed: Past.AddDays(1));
        var accessed = await File.GetInfo();
        accessed.LastModified.Should().Be(Past);
        accessed.LastAccessed.Should().Be(Past.AddDays(1));
    }

    [Test]
    [ExcludeOn(TUnit.Core.Enums.OS.Linux)]
    public async Task Creation_time_can_be_changed()
    {
        await File.Create();
        await File.SetTimes(created: Past);
        (await File.GetInfo()).Created.Should().Be(Past);
    }

    [Test]
    public async Task Times_before_1970_and_of_directories_can_be_set()
    {
        var time = new DateTimeOffset(1969, 12, 31, 23, 59, 58, 500, TimeSpan.Zero);
        await Temp.SetTimes(time);
        (await Temp.GetInfo()).LastModified.Should().Be(time);
    }

    [Test]
    public async Task Writing_updates_a_time_that_was_changed()
    {
        await Write(File, "a");
        await File.SetTimes(Past);
        await using (var stream = await File.OpenAppend())
        {
            await stream.WriteAsync("b"u8.ToArray());
        }

        (await File.GetInfo()).LastModified.Should().BeAfter(Past.AddYears(1));
    }

    [Test]
    public async Task Changing_what_does_not_exist_fails()
    {
        await ShouldFail(() => File.SetTimes(Past), FileSystemError.NotFound);
        await ShouldFail(() => File.SetAttributes(FileSystemAttributes.ReadOnly), FileSystemError.NotFound);
        await ShouldFail(() => Temp.File("missing/file").SetTimes(Past), FileSystemError.NotFound);
        await File.Create();
        await ShouldFail(() => Temp.SubDirectory("file").SetTimes(Past), FileSystemError.NotADirectory);
    }

    [Test]
    [ExcludeOn(TUnit.Core.Enums.OS.Windows)]
    public async Task Permissions_can_be_changed()
    {
        await File.Create();
        await File.SetPermissions(OwnerOnly | UnixPermissions.SetUser);
        (await File.GetInfo()).Permissions.Should().Be(OwnerOnly | UnixPermissions.SetUser);
        await Temp.SetPermissions(OwnerOnly | UnixPermissions.UserExecute);
        (await Temp.GetInfo()).Permissions.Should().Be(OwnerOnly | UnixPermissions.UserExecute);
        File.Invoking(f => { _ = f.SetPermissions((UnixPermissions)0x1000); }).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    [ExcludeOn(TUnit.Core.Enums.OS.Windows)]
    public async Task Copies_have_the_same_permissions()
    {
        await File.Create();
        await File.SetPermissions(OwnerOnly);
        await File.CopyTo(Temp.File("copy"));
        (await Temp.File("copy").GetInfo()).Permissions.Should().Be(OwnerOnly);
    }

    [Test]
    public async Task ReadOnly_can_be_set_and_removed()
    {
        await File.Create();
        var original = (await File.GetInfo()).Attributes;
        original.Should().NotHaveFlag(FileSystemAttributes.ReadOnly);
        await File.SetAttributes(original | FileSystemAttributes.ReadOnly);
        (await File.GetInfo()).Attributes.Should().Be(original | FileSystemAttributes.ReadOnly);
        await File.SetAttributes(original);
        (await File.GetInfo()).Attributes.Should().Be(original);
    }

    [Test]
    public async Task Unsupported_attributes_are_refused()
    {
        await File.Create();
        if (FileSystem.HasPermissions)
        {
            await ShouldFail(() => File.SetAttributes(FileSystemAttributes.System), FileSystemError.NotSupported);
        }
        else
        {
            await File.SetAttributes(FileSystemAttributes.System | FileSystemAttributes.Archive);
            (await File.GetInfo()).Attributes.Should().Be(FileSystemAttributes.System | FileSystemAttributes.Archive);
        }
    }

    [Test]
    public async Task Hidden_works_where_the_OS_has_it()
    {
        await File.Create();
        if (FileSystem.StoredAttributes.HasFlag(FileSystemAttributes.Hidden))
        {
            await File.SetAttributes(FileSystemAttributes.Hidden);
            (await File.GetInfo()).Attributes.Should().Be(FileSystemAttributes.Hidden);
            await File.SetAttributes(FileSystemAttributes.None);
            (await File.GetInfo()).Attributes.Should().Be(FileSystemAttributes.None);
        }
        else
        {
            await ShouldFail(() => File.SetAttributes(FileSystemAttributes.Hidden), FileSystemError.NotSupported);
        }
    }

    [Test]
    [ExcludeOn(TUnit.Core.Enums.OS.Windows)]
    public async Task Names_that_start_with_a_dot_are_hidden()
    {
        var file = Temp.File(".hidden");
        await file.Create();
        (await file.GetInfo()).Attributes.Should().Be(FileSystemAttributes.Hidden);
        await file.SetAttributes(FileSystemAttributes.Hidden | FileSystemAttributes.ReadOnly);
        (await file.GetInfo()).Attributes.Should().Be(FileSystemAttributes.Hidden | FileSystemAttributes.ReadOnly);
        await file.SetAttributes(FileSystemAttributes.None);
        (await file.GetInfo()).Attributes.Should().Be(FileSystemAttributes.Hidden);
    }

    [Test]
    public async Task Identity_follows_the_file()
    {
        await File.Create();
        await Temp.File("other").Create();
        var info = await File.GetInfo();
        info.Id.Should().NotBeNull();
        info.LinkCount.Should().Be(1);
        (await File.GetInfo()).Id.Should().Be(info.Id);
        (await Temp.File("other").GetInfo()).Id.Should().NotBe(info.Id);
        (await Temp.GetInfo()).Id.Should().NotBe(info.Id);
        await File.CopyTo(Temp.File("copy"));
        (await Temp.File("copy").GetInfo()).Id.Should().NotBe(info.Id);
        await Write(File, "changed");
        await File.MoveTo(Temp.File("moved"));
        (await Temp.File("moved").GetInfo()).Id.Should().Be(info.Id);
    }
}
