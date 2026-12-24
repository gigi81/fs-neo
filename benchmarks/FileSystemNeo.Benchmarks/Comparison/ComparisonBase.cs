using System.IO; // What this is compared with. The repository leaves it out of the implicit usings.
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Benchmarks.Comparison;

/// <summary>What the comparisons with System.IO have in common: a job, and a temporary directory to work in.</summary>
/// <remarks>
/// The baseline of each category is the asynchronous API of .NET, where there is one: it is the closest to what this library
/// does. The synchronous API is there to show what being asynchronous costs, to both.
/// </remarks>
[MemoryDiagnoser]
[SimpleJob(warmupCount: 2, iterationCount: 6)]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory, BenchmarkLogicalGroupRule.ByParams)]
[CategoriesColumn]
public abstract class ComparisonBase
{
    protected static IFileSystem FileSystem => NativeFileSystem.Current;

    /// <summary>In the temporary directory of the system: set TMPDIR (TMP on Windows) to measure another disk.</summary>
    protected string WorkPath { get; private set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        WorkPath = Directory.CreateTempSubdirectory("fs-neo-benchmarks-").FullName;
        Prepare();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        Release();
        Directory.Delete(WorkPath, recursive: true);
    }

    protected abstract void Prepare();

    protected virtual void Release()
    {
    }

    protected string CreateFile(string name, int size)
    {
        var path = Path.Combine(WorkPath, name);
        File.WriteAllBytes(path, CreateContent(size));
        return path;
    }

    protected static byte[] CreateContent(int size)
    {
        var content = new byte[size];
        new Random(42).NextBytes(content);
        return content;
    }
}
