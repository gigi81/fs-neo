using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

/// <summary>Checks on how the files of the OS are read, written and copied.</summary>
public class NativeFileTests() : FileSystemTest(FileSystemKind.Native)
{
    private static readonly FileOpenOptions ReadWrite = new() { Mode = FileOpenMode.OpenOrCreate, Access = FileOpenAccess.ReadWrite };

    [Test]
    [NotInParallel]
    public async Task Random_access_reuses_its_objects()
    {
        var buffer = new byte[16];
        await using var file = await Temp.File("file").OpenRandomAccess(ReadWrite);
        var allocated = await MeasureAllocations(async count =>
        {
            for (var i = 0; i < count; i++)
            {
                await file.Write(buffer, 0);
                _ = await file.Read(buffer, 0);
            }
        });
        allocated.Should().BeLessThan(32); // Two objects for each operation would be hundreds.
    }

    [Test]
    [NotInParallel]
    public async Task Streams_reuse_most_of_their_objects()
    {
        var buffer = new byte[16];
        await using var stream = await Temp.File("file").OpenReadWrite();
        var allocated = await MeasureAllocations(async count =>
        {
            for (var i = 0; i < count; i++)
            {
                stream.Position = 0;
                await stream.WriteAsync(buffer);
                stream.Position = 0;
                _ = await stream.ReadAsync(buffer); // ReadExactlyAsync would allocate by itself.
            }
        });

        // Part of them come from a cache of .NET that can miss when the work moves between threads. Without any reuse it is over 600.
        allocated.Should().BeLessThan(300);
    }

    [Test]
    [NotInParallel]
    public async Task Calls_on_the_thread_pool_reuse_the_same_objects()
    {
        await Write(Temp.File("file"), "content");
        await using var file = await Temp.File("file").OpenRandomAccess();
        var allocated = await MeasureAllocations(async count =>
        {
            for (var i = 0; i < count; i++)
            {
                _ = await file.GetLength();
            }
        });
        allocated.Should().BeLessThan(32); // Without any reuse it is over 100.
    }

    [Test]
    [NotInParallel]
    [ExcludeOn(TUnit.Core.Enums.OS.Windows)] // There, finding a file takes a handle and the path in another form.
    public async Task Checking_whether_a_file_exists_does_not_allocate()
    {
        await Write(Temp.File("file"), "content");
        var file = Temp.File("file");
        var allocated = await MeasureAllocations(async count =>
        {
            for (var i = 0; i < count; i++)
            {
                _ = await file.Exists();
            }
        });
        allocated.Should().BeLessThan(32);
    }

    [Test]
    public async Task Calls_at_the_same_time_do_not_mix_their_results()
    {
        await Write(Temp.File("file"), "content");
        var present = Temp.File("file");
        var missing = Temp.File("missing");
        await Task.WhenAll(Enumerable.Range(0, 32).Select(async worker =>
        {
            for (var i = 0; i < 500; i++)
            {
                var calls = new[] { present.Exists(), missing.Exists(), present.Exists() };
                (await calls[0]).Should().BeTrue();
                (await calls[1]).Should().BeFalse();
                await FluentActions.Awaiting(async () => await missing.Size()).Should().ThrowAsync<FileSystemException>();
                (await present.Size()).Should().Be(7);
                (await calls[2]).Should().BeTrue();
                if (worker % 4 == 0)
                {
                    using var cancellation = new CancellationTokenSource();
                    var cancelled = present.Exists(cancellation.Token);
                    cancellation.Cancel();
                    try
                    {
                        (await cancelled).Should().BeTrue(); // Too late to cancel.
                    }
                    catch (OperationCanceledException)
                    {
                    }
                }
            }
        }));
    }

    /// <summary>Gets how many bytes are allocated on average by each repetition of an action, which is given how many to do.</summary>
    /// <remarks>Counts the whole process, as the work is done by other threads.</remarks>
    private static async Task<long> MeasureAllocations(Func<int, Task> repeat)
    {
        const int Count = 5000;
        await repeat(100); // Fills the caches.
        var before = GC.GetTotalAllocatedBytes(precise: true);
        await repeat(Count);
        return (GC.GetTotalAllocatedBytes(precise: true) - before) / Count;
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
