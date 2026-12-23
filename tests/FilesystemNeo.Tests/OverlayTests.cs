using FilesystemNeo.Abstractions;

namespace FilesystemNeo.Tests;

/// <summary>An overlay on top of real files, which must never change.</summary>
public class OverlayTests() : FilesystemTest(FilesystemKind.Native)
{
    private readonly OverlayFilesystem _overlay = new();

    private IDirectory Over => _overlay.DirectoryFromPath(Temp.Path);

    [Before(Test)]
    public async Task CreateFiles()
    {
        await Temp.SubDirectory("dir").SubDirectory("sub").Create();
        await Write(Temp.File("file"), "content");
        await Write(Temp.SubDirectory("dir").File("a"), "aaa");
        await Write(Temp.SubDirectory("dir").SubDirectory("sub").File("b"), "bb");
    }

    [After(Test)]
    public async Task CheckFiles() =>
        (await Describe(Temp)).Should().Equal("dir/", "dir/a=aaa", "dir/sub/", "dir/sub/b=bb", "file=content");

    [Test]
    public async Task Real_files_are_visible() => (await Describe(Over)).Should().Equal(await Describe(Temp));

    [Test]
    public async Task Changes_are_visible_only_in_the_overlay()
    {
        await using (var stream = await Over.File("file").OpenWrite())
        {
            await stream.WriteAsync("C"u8.ToArray());
        }

        await using (var stream = await Over.SubDirectory("dir").File("a").OpenAppend())
        {
            await stream.WriteAsync("A"u8.ToArray());
        }

        await Write(Over.File("new"), "new");
        await Over.SubDirectory("dir").SubDirectory("sub").Delete(recursive: true);
        (await Describe(Over)).Should().Equal("dir/", "dir/a=aaaA", "file=Content", "new=new");
        (await new OverlayFilesystem().DirectoryFromPath(Temp.Path).File("new").Exists()).Should().BeFalse();
    }

    [Test]
    public async Task Deleted_directories_come_back_empty()
    {
        await Over.SubDirectory("dir").Delete(recursive: true);
        (await Over.SubDirectory("dir").File("a").Exists()).Should().BeFalse();
        await Over.SubDirectory("dir").Create();
        (await Describe(Over)).Should().Equal("dir/", "file=content");
    }

    [Test]
    public async Task Real_directories_can_be_moved_with_their_changes()
    {
        await Write(Over.SubDirectory("dir").File("new"), "new");
        await Over.SubDirectory("dir").File("a").Delete();
        await Over.SubDirectory("dir").MoveTo(Over.SubDirectory("moved"));
        await Write(Over.SubDirectory("moved").SubDirectory("sub").File("b"), "changed");
        (await Describe(Over)).Should().Equal("file=content", "moved/", "moved/new=new", "moved/sub/", "moved/sub/b=changed");
    }

    [Test]
    public async Task A_copy_of_a_real_file_is_independent()
    {
        await Over.File("file").CopyTo(Over.File("copy"));
        await Write(Over.File("copy"), "changed");
        await Over.File("file").MoveTo(Over.File("moved"));
        await Write(Over.File("file"), "another");
        (await Read(Over.File("copy"))).Should().Be("changed");
        (await Read(Over.File("moved"))).Should().Be("content");
        (await Read(Over.File("file"))).Should().Be("another");
    }

    [Test]
    public async Task Metadata_comes_from_the_real_file_until_it_changes()
    {
        var real = await Temp.File("file").GetInfo();
        (await Over.File("file").GetInfo()).Should().Be(real);
        await Task.Delay(50);
        await using (var stream = await Over.File("file").OpenAppend())
        {
            await stream.WriteAsync(new byte[1]);
        }

        var changed = await Over.File("file").GetInfo();
        (changed.Size, changed.Created).Should().Be((8, real.Created));
        changed.LastModified.Should().BeAfter(real.LastModified);
    }

    [Test]
    public async Task Files_open_in_the_overlay_are_locked()
    {
        await using (await Over.File("file").OpenRead())
        {
            await using (await Over.File("file").OpenAppend())
            {
                await ShouldFail(() => Over.File("file").OpenWrite(), FileSystemError.InUse);
            }

            await ShouldFail(() => Temp.File("file").OpenWrite(), FileSystemError.InUse);
        }

        await using (await Over.File("file").OpenWrite())
        {
            await ShouldFail(() => Over.File("file").OpenRead(), FileSystemError.InUse);
        }
    }

    [Test]
    public async Task Readers_see_what_is_appended_after_they_opened_the_file()
    {
        await using var reader = await Over.File("file").OpenRead();
        await using var writer = await Over.File("file").OpenAppend();
        await writer.WriteAsync("!"u8.ToArray());
        Encoding.UTF8.GetString(await ReadAll(reader)).Should().Be("content!");
    }

    [Test]
    public async Task Overlays_can_be_stacked()
    {
        await Write(Over.File("new"), "new");
        var top = new OverlayFilesystem(_overlay).DirectoryFromPath(Temp.Path);
        await top.File("new").Delete();
        await top.File("file").Delete();
        (await Describe(top)).Should().Equal("dir/", "dir/a=aaa", "dir/sub/", "dir/sub/b=bb");
        (await Read(Over.File("new"))).Should().Be("new");
    }

    /// <summary>Does the same random operations here and on a real copy, expecting the same results and errors.</summary>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task Behaves_like_the_real_filesystem(int seed)
    {
        // The copy cannot be inside the directory that must not change.
        var copy = Temp.Parent!.SubDirectory(Temp.Name + "-copy");
        var memory = new InMemoryFilesystem().Root.SubDirectory("copy");
        try
        {
            foreach (var target in new[] { copy, memory })
            {
                await target.SubDirectory("dir").SubDirectory("sub").Create();
                await Write(target.File("file"), "content");
                await Write(target.SubDirectory("dir").File("a"), "aaa");
                await Write(target.SubDirectory("dir").SubDirectory("sub").File("b"), "bb");
            }

            var random = new Random(seed);
            for (var i = 0; i < 300; i++)
            {
                var (operation, first, second) = (random.Next(9), random.Next(20), random.Next(20));
                var expected = await Apply(copy, operation, first, second);
                (await Apply(Over, operation, first, second)).Should().Be(expected, "of step {0}: {1} {2} {3}", i, operation, first, second);
                (await Apply(memory, operation, first, second)).Should().Be(expected, "of step {0}: {1} {2} {3}", i, operation, first, second);
                var content = await Describe(copy);
                (await Describe(Over)).Should().Equal(content);
                (await Describe(memory)).Should().Equal(content);
            }
        }
        finally
        {
            await copy.Delete(recursive: true);
        }
    }

    private static async Task<FileSystemError?> Apply(IDirectory root, int operation, int first, int second)
    {
        string[] names = ["file", "a", "b", "dir", "sub"];
        IDirectory Parent(int i) => (i / 5) switch
        {
            0 => root,
            1 => root.SubDirectory("dir"),
            2 => root.SubDirectory("dir").SubDirectory("sub"),
            _ => root.SubDirectory("sub"),
        };
        IFile File(int i) => Parent(i).File(names[i % 5]);
        IDirectory Directory(int i) => Parent(i).SubDirectory(names[i % 5]);

        try
        {
            switch (operation)
            {
                case 0:
                    await Write(File(first), $"{second}");
                    break;
                case 1:
                    await using (var stream = await File(first).OpenReadWrite())
                    {
                        stream.Position = second;
                        await stream.WriteAsync("x"u8.ToArray());
                    }

                    break;
                case 2:
                    await using (var stream = await File(first).OpenAppend())
                    {
                        await stream.WriteAsync("y"u8.ToArray());
                    }

                    break;
                case 3:
                    await File(first).Delete();
                    break;
                case 4:
                    await File(first).CopyTo(File(second), overwrite: first % 2 == 0);
                    break;
                case 5:
                    await File(first).MoveTo(File(second), overwrite: first % 2 == 0);
                    break;
                case 6:
                    await Directory(first).Create();
                    break;
                case 7:
                    await Directory(first).Delete(recursive: second % 4 == 0);
                    break;
                default:
                    await Directory(first).MoveTo(Directory(second));
                    break;
            }

            return null;
        }
        catch (FileSystemException e)
        {
            // Windows reports some errors differently, like a file used as a directory: just check that it is an error.
            return OperatingSystem.IsWindows() ? FileSystemError.Unknown : e.Error;
        }
    }

    private static async Task<List<string>> Describe(IDirectory directory, string prefix = "")
    {
        var lines = new List<string>();
        await foreach (var entry in directory.GetEntries())
        {
            if (entry is IDirectory child)
            {
                lines.Add($"{prefix}{entry.Name}/");
                lines.AddRange(await Describe(child, $"{prefix}{entry.Name}/"));
            }
            else
            {
                lines.Add($"{prefix}{entry.Name}={await Read((IFile)entry)}");
            }
        }

        lines.Sort(StringComparer.Ordinal);
        return lines;
    }
}
