using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

/// <summary>Checks that need links, permissions or an independent program to compare with.</summary>
[ExcludeOn(TUnit.Core.Enums.OS.Windows)]
public class UnixTests() : FileSystemTest(FileSystemKind.Native)
{
    [Test]
    public async Task Other_programs_agree_on_the_content()
    {
        await Write(Temp.File("ours"), "from us");
        (await Shell("cat ours")).Should().Be("from us");
        await Shell("printf 'from them' > theirs");
        (await Read(Temp.File("theirs"))).Should().Be("from them");
    }

    [Test]
    public async Task Other_programs_agree_on_the_metadata()
    {
        await Shell("printf 12345 > file && touch -a -t 200102030405.06 file && touch -m -t 201112131415.16 file");
        var format = OperatingSystem.IsMacOS() ? "-f '%z %a %m'" : "-c '%s %X %Y'";
        var info = await Temp.File("file").GetInfo();
        $"{info.Size} {info.LastAccessed.ToUnixTimeSeconds()} {info.LastModified.ToUnixTimeSeconds()}"
            .Should().Be(await Shell($"stat {format} file"));
    }

    [Test]
    public async Task New_entries_have_the_default_permissions()
    {
        // The mode is what gets corrupted when the calling convention of open is wrong.
        await Temp.File("ours").Create();
        await Temp.SubDirectory("our-dir").Create();
        await Shell("touch theirs && mkdir their-dir");
        (await Mode("ours")).Should().Be(await Mode("theirs"));
        (await Mode("our-dir")).Should().Be(await Mode("their-dir"));
    }

    [Test]
    public async Task CopyTo_keeps_the_permissions()
    {
        await Shell("touch script && chmod 750 script");
        await Temp.File("script").CopyTo(Temp.File("copy"));
        (await Mode("copy")).Should().Be("750");
    }

    [Test]
    public async Task Links_are_followed()
    {
        await Shell("mkdir dir && printf 123 > file && ln -s dir to-dir && ln -s file to-file && ln -s missing dangling && ln -s loop loop");
        (await Temp.SubDirectory("to-dir").Exists()).Should().BeTrue();
        (await Temp.File("to-dir").Exists()).Should().BeFalse();
        (await Temp.File("dangling").Exists()).Should().BeTrue();
        (await Temp.File("loop").Exists()).Should().BeTrue();
        (await Temp.SubDirectory("dangling").Exists()).Should().BeFalse();
        var info = await Temp.File("to-file").GetInfo();
        (info.IsSymbolicLink, info.Size, info.Type).Should().Be((true, 3, FileSystemEntryType.File));
        (await Temp.GetDirectories().Select(d => d.Name).ToListAsync()).Should().BeEquivalentTo("dir", "to-dir");
        (await Temp.GetFiles().Select(f => f.Name).ToListAsync()).Should().BeEquivalentTo("file", "to-file", "dangling", "loop");
    }

    [Test]
    public async Task Delete_and_size_never_follow_links()
    {
        await Shell("mkdir kept tree tree/sub && printf 123 > kept/file && ln -s ../kept tree/link && ln -s ../../kept tree/sub/link && printf 1 > tree/a");
        (await Temp.SubDirectory("tree").Size()).Should().Be(1);
        await Temp.SubDirectory("tree").Delete(recursive: true);
        (await Temp.SubDirectory("tree").Exists()).Should().BeFalse();
        (await Read(Temp.SubDirectory("kept").File("file"))).Should().Be("123");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Deleting_a_link_keeps_the_target(bool recursive)
    {
        await Shell("mkdir kept && printf 123 > kept/file && ln -s kept link && ln -s kept/file file-link");
        await Temp.SubDirectory("link").Delete(recursive);
        await ShouldFail(() => Temp.SubDirectory("file-link").Delete(recursive), FileSystemError.NotADirectory);
        await Temp.File("file-link").Delete();
        await Shell("ln -s missing dangling");
        await ShouldFail(() => Temp.SubDirectory("dangling").Delete(recursive), FileSystemError.NotFound);
        await Temp.File("dangling").Delete();
        (await Read(Temp.SubDirectory("kept").File("file"))).Should().Be("123");
        (await Temp.GetEntries().ToListAsync()).Should().ContainSingle();
    }

    [Test]
    public async Task CopyTo_detects_hard_links_to_the_same_file()
    {
        await Shell("printf 123 > a && ln a b");
        await ShouldFail(() => Temp.File("a").CopyTo(Temp.File("b"), overwrite: true), FileSystemError.InUse);
        (await Read(Temp.File("a"))).Should().Be("123");
    }

    [Test]
    public async Task MoveTo_works_on_other_names_of_the_same_file()
    {
        await Shell("mkdir dir && printf 123 > a && ln a b && ln a dir/A && ln -s . here");
        await Temp.File("a").MoveTo(Temp.File("here/a"), overwrite: true); // Just another way to say the same.
        (await Temp.File("a").Exists()).Should().BeTrue();
        await Temp.File("a").MoveTo(Temp.File("b"), overwrite: true);
        (await Temp.File("a").Exists()).Should().BeFalse();
        (await Read(Temp.File("b"))).Should().Be("123");
        await Temp.File("dir/A").MoveTo(Temp.File("A"), overwrite: true);
        (await Read(Temp.File("A"))).Should().Be("123");
    }

    [Test]
    public async Task Atomic_replacements_keep_the_permissions_and_the_target_of_links()
    {
        await Shell("printf old > file && chmod 640 file && ln -s file link");
        await Temp.File("file").WriteAllTextAtomic("new");
        (await Mode("file")).Should().Be("640");
        await Temp.File("link").WriteAllTextAtomic("newer");
        (await Read(Temp.File("file"))).Should().Be("new");
        (await Temp.File("link").GetLinkTarget()).Should().BeNull();
    }

    [Test]
    public async Task Inaccessible_files_do_not_exist()
    {
        Skip.When(await Shell("id -u") == "0", "Root can access everything.");
        await Shell("mkdir denied && touch denied/file && chmod 0 denied");
        (await Temp.SubDirectory("denied").File("file").Exists()).Should().BeFalse();
        await ShouldFail(() => Temp.SubDirectory("denied").File("file").Size().AsTask(), FileSystemError.AccessDenied);
        await Shell("chmod 700 denied");
    }

    [Test]
    public async Task Special_files_work()
    {
        var device = FileSystem.FileFromPath("/dev/null");
        (await device.GetInfo()).Type.Should().Be(FileSystemEntryType.Other);
        await using var stream = await device.OpenReadWrite();
        stream.CanSeek.Should().BeFalse();
        await stream.WriteAsync(new byte[10]);
        (await stream.ReadAsync(new byte[10])).Should().Be(0);
    }

    [Test]
    public async Task Relative_paths_start_from_the_current_directory()
    {
        var current = Environment.GetEnvironmentVariable("PWD");
        Skip.When(current is null, "The shell did not provide the current directory.");
        var actual = FileSystem.DirectoryFromPath(".");
        (await actual.Exists()).Should().BeTrue();
        FileSystem.FileFromPath("x/../y").Path.Should().Be(actual.File("y").Path);
    }

    [Test]
    public async Task Descriptors_can_be_listed_while_they_come_and_go()
    {
        await Temp.File("a").Create();
        using var done = new CancellationTokenSource();
        var others = Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            while (!done.IsCancellationRequested)
            {
                await (await Temp.File("a").OpenRead()).DisposeAsync();
            }
        })).ToList();
        for (var i = 0; i < 200; i++)
        {
            (await FileSystem.DirectoryFromPath("/dev/fd").GetEntries().CountAsync()).Should().BePositive();
        }

        await done.CancelAsync();
        await Task.WhenAll(others);
    }

    [Test]
    [NotInParallel] // The other tests open and close descriptors of the same process.
    public async Task Descriptors_are_not_leaked()
    {
        await Temp.SubDirectory("dir").Create();
        await Write(Temp.File("a"), "x");

        var before = await CountDescriptors();
        for (var i = 0; i < 300; i++)
        {
            await Read(Temp.File("a"));
            await Temp.GetEntries().ToListAsync();
            await Temp.File("a").CopyTo(Temp.File("b"), overwrite: true);
            await FluentActions.Awaiting(() => Temp.File("dir").OpenRead()).Should().ThrowAsync<FileSystemException>();
        }

        (await CountDescriptors()).Should().BeLessThan(before + 50);
    }

    private async Task<int> CountDescriptors() =>
        await FileSystem.DirectoryFromPath("/dev/fd").GetEntries().CountAsync();

    private Task<string> Mode(string name) =>
        Shell($"stat {(OperatingSystem.IsMacOS() ? "-f %Lp" : "-c %a")} {name}");

    [Test]
    public async Task Metadata_is_the_same_that_the_OS_reports()
    {
        await Shell("touch file && chmod 640 file && ln file other");
        var info = await Temp.File("file").GetInfo();
        info.LinkCount.Should().Be(2);
        info.Id.Should().Be((await Temp.File("other").GetInfo()).Id);
        ((int)info.Permissions!.Value).Should().Be(Convert.ToInt32("640", 8));
        info.UserId.ToString().Should().Be(await Shell("id -u"));
        info.Id!.Value.Index.ToString().Should().Be((await Shell("ls -i file")).Split(' ')[0]);
    }

    [Test]
    public async Task Changes_are_seen_by_the_OS()
    {
        await Temp.File("file").Create();
        await Temp.File("file").SetPermissions(UnixPermissions.UserRead | UnixPermissions.GroupRead);
        await Temp.File("link").CreateSymbolicLink("file");
        (await Shell("ls -l file | cut -c1-10")).Should().Be("-r--r-----");
        (await Shell("readlink link")).Should().Be("file");
    }

    [Test]
    public async Task Inaccessible_directories_can_be_skipped()
    {
        await Shell("mkdir -p open closed/inside && touch open/file && chmod 000 closed");
        try
        {
            if (await Shell("ls closed >/dev/null 2>&1 && echo root || echo user") == "root")
            {
                return; // Permissions do not apply.
            }

            var options = new ListOptions { Recursive = true };
            await ShouldFail(async () => await Temp.GetEntries(options).CountAsync(), FileSystemError.AccessDenied);
            (await Temp.GetEntries(options with { IgnoreInaccessible = true }).Select(e => e.Name).ToListAsync())
                .Should().BeEquivalentTo("open", "closed", "file");
        }
        finally
        {
            await Shell("chmod 700 closed");
        }
    }

    [Test]
    public async Task Impossible_preallocation_fails_without_leaving_the_file()
    {
        await ShouldFail(
            () => Temp.File("huge").Open(new()
            {
                Mode = FileOpenMode.CreateNew, Access = FileOpenAccess.Write, PreallocationSize = 1L << 55,
            }),
            FileSystemError.NoSpace);
        (await Temp.File("huge").Exists()).Should().BeFalse();
    }

    [Test]
    public async Task Special_files_have_no_random_access() =>
        await ShouldFail(() => FileSystem.FileFromPath("/dev/null").OpenRandomAccess(), FileSystemError.NotSupported);
}
