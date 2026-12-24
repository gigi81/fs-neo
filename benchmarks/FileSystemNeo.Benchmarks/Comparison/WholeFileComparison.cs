using System.IO; // What this is compared with. The repository leaves it out of the implicit usings.
using BenchmarkDotNet.Attributes;
using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Benchmarks.Comparison;

/// <summary>Reading and writing a whole file at once. Writing replaces the content of an existing file.</summary>
public class WholeFileComparison : ComparisonBase
{
    private byte[] _content = [];
    private string _sourcePath = "";
    private string _targetPath = "";
    private IFile _source = null!;
    private IFile _target = null!;

    [Params(4 * 1024, 1024 * 1024)]
    public int Size { get; set; }

    protected override void Prepare()
    {
        _content = CreateContent(Size);
        _sourcePath = CreateFile("source", Size);
        _targetPath = CreateFile("target", Size);
        _source = FileSystem.FileFromPath(_sourcePath);
        _target = FileSystem.FileFromPath(_targetPath);
    }

    [BenchmarkCategory("Read"), Benchmark(Baseline = true, Description = ".NET, async")]
    public Task<byte[]> DotNetRead() => File.ReadAllBytesAsync(_sourcePath);

    [BenchmarkCategory("Read"), Benchmark(Description = ".NET, sync")]
    public byte[] DotNetReadSync() => File.ReadAllBytes(_sourcePath);

    [BenchmarkCategory("Read"), Benchmark(Description = "FileSystemNeo")]
    public Task<byte[]> NeoRead() => _source.ReadAllBytes();

    [BenchmarkCategory("Write"), Benchmark(Baseline = true, Description = ".NET, async")]
    public Task DotNetWrite() => File.WriteAllBytesAsync(_targetPath, _content);

    [BenchmarkCategory("Write"), Benchmark(Description = ".NET, sync")]
    public void DotNetWriteSync() => File.WriteAllBytes(_targetPath, _content);

    [BenchmarkCategory("Write"), Benchmark(Description = "FileSystemNeo")]
    public Task NeoWrite() => _target.WriteAllBytes(_content);
}
