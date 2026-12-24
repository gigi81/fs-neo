using System.IO; // What this is compared with. The repository leaves it out of the implicit usings.
using BenchmarkDotNet.Attributes;
using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Benchmarks.Comparison;

/// <summary>The operations on a file that do not go through its content, and copying it.</summary>
/// <remarks>.NET has no asynchronous version of any of them, so the synchronous one is the baseline.</remarks>
public class EntryComparison : ComparisonBase
{
    private const int FileSize = 1024 * 1024;

    private string _sourcePath = "";
    private string _copyPath = "";
    private string _firstPath = "";
    private string _secondPath = "";
    private string _newPath = "";
    private IFile _source = null!;
    private IFile _copy = null!;
    private IFile _first = null!;
    private IFile _second = null!;
    private IFile _new = null!;

    protected override void Prepare()
    {
        _sourcePath = CreateFile("source", FileSize);
        _copyPath = CreateFile("copy", FileSize);
        _firstPath = CreateFile("first", 1);
        _secondPath = Path.Combine(WorkPath, "second");
        _newPath = Path.Combine(WorkPath, "new");
        _source = FileSystem.FileFromPath(_sourcePath);
        _copy = FileSystem.FileFromPath(_copyPath);
        _first = FileSystem.FileFromPath(_firstPath);
        _second = FileSystem.FileFromPath(_secondPath);
        _new = FileSystem.FileFromPath(_newPath);
    }

    [BenchmarkCategory("Exists"), Benchmark(Baseline = true, Description = ".NET, sync")]
    public bool DotNetExists() => File.Exists(_sourcePath);

    [BenchmarkCategory("Exists"), Benchmark(Description = "FileSystemNeo")]
    public ValueTask<bool> NeoExists() => _source.Exists();

    [BenchmarkCategory("Info"), Benchmark(Baseline = true, Description = ".NET, sync")]
    public long DotNetInfo()
    {
        var info = new FileInfo(_sourcePath);
        return info.Length + info.LastWriteTimeUtc.Ticks;
    }

    [BenchmarkCategory("Info"), Benchmark(Description = "FileSystemNeo")]
    public async Task<long> NeoInfo()
    {
        var info = await _source.GetInfo();
        return info.Size + info.LastModified.UtcTicks;
    }

    [BenchmarkCategory("CreateDelete"), Benchmark(Baseline = true, Description = ".NET, sync")]
    public void DotNetCreateAndDelete()
    {
        File.Create(_newPath, bufferSize: 0).Dispose();
        File.Delete(_newPath);
    }

    [BenchmarkCategory("CreateDelete"), Benchmark(Description = "FileSystemNeo")]
    public async Task NeoCreateAndDelete()
    {
        await _new.Create();
        await _new.Delete();
    }

    // There and back, so that every call finds the same files.
    [BenchmarkCategory("Move"), Benchmark(Baseline = true, Description = ".NET, sync", OperationsPerInvoke = 2)]
    public void DotNetMove()
    {
        File.Move(_firstPath, _secondPath);
        File.Move(_secondPath, _firstPath);
    }

    [BenchmarkCategory("Move"), Benchmark(Description = "FileSystemNeo", OperationsPerInvoke = 2)]
    public async Task NeoMove()
    {
        await _first.MoveTo(_second);
        await _second.MoveTo(_first);
    }

    [BenchmarkCategory("Copy"), Benchmark(Baseline = true, Description = ".NET, sync")]
    public void DotNetCopy() => File.Copy(_sourcePath, _copyPath, overwrite: true);

    [BenchmarkCategory("Copy"), Benchmark(Description = "FileSystemNeo")]
    public Task NeoCopy() => _source.CopyTo(_copy, overwrite: true);
}
