using System.IO; // What this is compared with. The repository leaves it out of the implicit usings.
using BenchmarkDotNet.Attributes;
using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Benchmarks.Comparison;

/// <summary>Reading and writing a file of 16 MB through a stream, in chunks. Opening and closing it is included.</summary>
/// <remarks>
/// No stream has a buffer, which is the default of this library and the fastest way for .NET too with chunks of these sizes: the
/// default one of <see cref="FileStream"/> is 4 KB. The streams of .NET are opened for asynchronous use when they are used so,
/// which only matters on Windows.
/// </remarks>
public class StreamComparison : ComparisonBase
{
    private const int FileSize = 16 * 1024 * 1024;

    private byte[] _buffer = [];
    private string _sourcePath = "";
    private string _targetPath = "";
    private IFile _source = null!;
    private IFile _target = null!;

    [Params(4 * 1024, 128 * 1024)]
    public int ChunkSize { get; set; }

    protected override void Prepare()
    {
        _buffer = CreateContent(ChunkSize);
        _sourcePath = CreateFile("source", FileSize);
        _targetPath = CreateFile("target", FileSize);
        _source = FileSystem.FileFromPath(_sourcePath);
        _target = FileSystem.FileFromPath(_targetPath);
    }

    [BenchmarkCategory("Read"), Benchmark(Baseline = true, Description = ".NET, async")]
    public async Task<long> DotNetRead()
    {
        await using var stream = OpenDotNet(_sourcePath, FileMode.Open, FileAccess.Read, FileOptions.Asynchronous);
        return await ReadToEnd(stream);
    }

    [BenchmarkCategory("Read"), Benchmark(Description = ".NET, sync")]
    public long DotNetReadSync()
    {
        using var stream = OpenDotNet(_sourcePath, FileMode.Open, FileAccess.Read, FileOptions.None);
        long total = 0;
        while (stream.Read(_buffer) is var count and > 0)
        {
            total += count;
        }

        return total;
    }

    [BenchmarkCategory("Read"), Benchmark(Description = "FileSystemNeo")]
    public async Task<long> NeoRead()
    {
        await using var stream = await _source.OpenRead();
        return await ReadToEnd(stream);
    }

    [BenchmarkCategory("Write"), Benchmark(Baseline = true, Description = ".NET, async")]
    public async Task DotNetWrite()
    {
        await using var stream = OpenDotNet(_targetPath, FileMode.OpenOrCreate, FileAccess.Write, FileOptions.Asynchronous);
        await WriteAll(stream);
    }

    [BenchmarkCategory("Write"), Benchmark(Description = ".NET, sync")]
    public void DotNetWriteSync()
    {
        using var stream = OpenDotNet(_targetPath, FileMode.OpenOrCreate, FileAccess.Write, FileOptions.None);
        for (var written = 0; written < FileSize; written += _buffer.Length)
        {
            stream.Write(_buffer);
        }
    }

    [BenchmarkCategory("Write"), Benchmark(Description = "FileSystemNeo")]
    public async Task NeoWrite()
    {
        await using var stream = await _target.OpenWrite();
        await WriteAll(stream);
    }

    private static FileStream OpenDotNet(string path, FileMode mode, FileAccess access, FileOptions options) =>
        new(path, mode, access, access == FileAccess.Read ? FileShare.Read : FileShare.None, bufferSize: 0, options);

    private async Task<long> ReadToEnd(Stream stream)
    {
        long total = 0;
        while (await stream.ReadAsync(_buffer) is var count and > 0)
        {
            total += count;
        }

        return total;
    }

    private async Task WriteAll(Stream stream)
    {
        for (var written = 0; written < FileSize; written += _buffer.Length)
        {
            await stream.WriteAsync(_buffer);
        }
    }
}
