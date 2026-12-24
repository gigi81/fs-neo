using System.IO; // What this is compared with. The repository leaves it out of the implicit usings.
using BenchmarkDotNet.Attributes;
using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Benchmarks.Comparison;

/// <summary>Listing 1,000 files: in one directory, in a tree of 111 directories, and with their sizes and times.</summary>
/// <remarks>.NET can only list synchronously, so that is the baseline.</remarks>
public class ListingComparison : ComparisonBase
{
    private const int FileCount = 1000;

    private static readonly ListOptions Recursive = new() { Recursive = true };

    private string _flatPath = "";
    private string _treePath = "";
    private IDirectory _flat = null!;
    private IDirectory _tree = null!;

    protected override void Prepare()
    {
        _flatPath = Path.Combine(WorkPath, "flat");
        _treePath = Path.Combine(WorkPath, "tree");
        Directory.CreateDirectory(_flatPath);
        for (var i = 0; i < FileCount; i++)
        {
            File.WriteAllBytes(Path.Combine(_flatPath, $"file-{i:D4}.txt"), [1, 2, 3]);

            // Ten files in each of the 100 directories at the bottom.
            var directory = Path.Combine(_treePath, $"{i / 100}", $"{i / 10 % 10}");
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, $"file-{i:D4}.txt"), [1, 2, 3]);
        }

        _flat = FileSystem.DirectoryFromPath(_flatPath);
        _tree = FileSystem.DirectoryFromPath(_treePath);
    }

    [BenchmarkCategory("Flat"), Benchmark(Baseline = true, Description = ".NET, sync")]
    public int DotNetFlat() => Check(Directory.EnumerateFiles(_flatPath).Count());

    [BenchmarkCategory("Flat"), Benchmark(Description = "FileSystemNeo")]
    public async Task<int> NeoFlat() => Check(await Count(_flat.GetFiles()));

    [BenchmarkCategory("Recursive"), Benchmark(Baseline = true, Description = ".NET, sync")]
    public int DotNetRecursive() => Check(Directory.EnumerateFiles(_treePath, "*", SearchOption.AllDirectories).Count());

    [BenchmarkCategory("Recursive"), Benchmark(Description = "FileSystemNeo")]
    public async Task<int> NeoRecursive() => Check(await Count(_tree.GetFiles(Recursive)));

    [BenchmarkCategory("WithInfo"), Benchmark(Baseline = true, Description = ".NET, sync")]
    public long DotNetWithInfo()
    {
        long total = 0;
        var count = 0;
        foreach (var info in new DirectoryInfo(_flatPath).EnumerateFiles())
        {
            // The information is only read when it is asked for.
            total += info.Length + info.LastWriteTimeUtc.Ticks;
            count++;
        }

        Check(count);
        return total;
    }

    [BenchmarkCategory("WithInfo"), Benchmark(Description = "FileSystemNeo")]
    public async Task<long> NeoWithInfo()
    {
        long total = 0;
        var count = 0;
        await foreach (var (_, info) in _flat.GetEntriesWithInfo())
        {
            total += info.Size + info.LastModified.UtcTicks;
            count++;
        }

        Check(count);
        return total;
    }

    private static async Task<int> Count(IAsyncEnumerable<IFile> files)
    {
        var count = 0;
        await foreach (var _ in files)
        {
            count++;
        }

        return count;
    }

    private static int Check(int count) =>
        count == FileCount ? count : throw new InvalidOperationException($"{count} files were listed instead of {FileCount}.");
}
