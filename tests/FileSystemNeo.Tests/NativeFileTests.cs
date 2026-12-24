using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

/// <summary>Checks on how the files of the OS are read, written and copied.</summary>
public class NativeFileTests() : FileSystemTest(FileSystemKind.Native)
{
    private static readonly FileOpenOptions ReadWrite = new() { Mode = FileOpenMode.OpenOrCreate, Access = FileOpenAccess.ReadWrite };

    [Test]
    [NotInParallel]
    public async Task Reads_and_writes_reuse_their_objects()
    {
        const int Count = 2000;
        var buffer = new byte[16];
        await using var stream = await Temp.File("stream").OpenReadWrite();
        await using var file = await Temp.File("random").OpenRandomAccess(ReadWrite);
        await Run(100); // Fills the caches.

        // Of the whole process, as the work is done by other threads. Two objects for each operation would be many more.
        var before = GC.GetTotalAllocatedBytes(precise: true);
        await Run(Count);
        var allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
        (allocated / (4 * Count)).Should().BeLessThan(32);

        async Task Run(int count)
        {
            for (var i = 0; i < count; i++)
            {
                stream.Position = 0;
                await stream.WriteAsync(buffer);
                stream.Position = 0;
                await stream.ReadExactlyAsync(buffer);
                await file.Write(buffer, 0);
                _ = await file.Read(buffer, 0);
            }
        }
    }

    [Test]
    public async Task Awaiting_twice_does_not_disturb_the_next_operation()
    {
        await Write(Temp.File("file"), "content");
        await using var file = await Temp.File("file").OpenRandomAccess();
        var buffer = new byte[7];
        var first = file.Read(buffer, 0);
        (await first).Should().Be(7);
        var second = file.Read(buffer, 3);
        await FluentActions.Awaiting(async () => await first).Should().ThrowAsync<InvalidOperationException>();
        (await second).Should().Be(4);
    }

    [Test]
    public async Task Failed_operations_can_be_followed_by_others()
    {
        await Write(Temp.File("file"), "content");
        await using var file = await Temp.File("file").OpenRandomAccess();
        var buffer = new byte[7];
        for (var i = 0; i < 100; i++)
        {
            // Some are cancelled before they start, some while they run, and some too late.
            using var cancellation = new CancellationTokenSource();
            var reads = Enumerable.Range(0, 8).Select(_ => TryRead(cancellation.Token)).ToList();
            await cancellation.CancelAsync();
            (await Task.WhenAll(reads)).Should().OnlyContain(result => result == "content" || result == null);
            (await file.Read(buffer, 0)).Should().Be(7);
        }

        async Task<string?> TryRead(CancellationToken cancellationToken)
        {
            var content = new byte[7];
            try
            {
                return Encoding.UTF8.GetString(content, 0, await file.Read(content, 0, cancellationToken));
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }
    }

    [Test]
    public async Task Big_files_are_copied_completely()
    {
        var content = new byte[(16 * 1024 * 1024 * 2) + 12345];
        new Random(1).NextBytes(content);
        await Temp.File("file").WriteAllBytes(content);
        await Temp.File("file").CopyTo(Temp.File("copy"));
        (await Temp.File("copy").ReadAllBytes()).AsSpan().SequenceEqual(content).Should().BeTrue();
    }

    [Test]
    [ExcludeOn(TUnit.Core.Enums.OS.Windows | TUnit.Core.Enums.OS.MacOS)]
    public async Task Files_of_other_filesystems_that_claim_to_be_empty_are_copied()
    {
        var source = FileSystem.FileFromPath("/proc/version");
        await source.CopyTo(Temp.File("copy"));
        (await Temp.File("copy").ReadAllText()).Should().NotBeEmpty().And.Be(await source.ReadAllText());
    }
}
