using System.IO; // What this is compared with. The repository leaves it out of the implicit usings.
using BenchmarkDotNet.Attributes;
using FileSystemNeo.Abstractions;
using Microsoft.Win32.SafeHandles;

namespace FileSystemNeo.Benchmarks.Comparison;

/// <summary>
/// Reading and writing blocks of 4 KB at random offsets of an open file of 16 MB, one after the other. The times are per block.
/// </summary>
public class RandomAccessComparison : ComparisonBase
{
    private const int BlockSize = 4 * 1024;
    private const int BlockCount = 4 * 1024;
    private const int Operations = 1024;

    private readonly byte[] _buffer = CreateContent(BlockSize);
    private long[] _offsets = [];
    private SafeFileHandle _asyncHandle = null!;
    private SafeFileHandle _syncHandle = null!;
    private IRandomAccessFile _file = null!;

    protected override void Prepare()
    {
        var random = new Random(42);
        _offsets = [.. Enumerable.Range(0, Operations).Select(_ => (long)random.Next(BlockCount) * BlockSize)];

        // A file for each, as they are open at the same time and nobody shares them.
        _asyncHandle = File.OpenHandle(
            CreateFile("async", BlockSize * BlockCount), FileMode.Open, FileAccess.ReadWrite, FileShare.None, FileOptions.Asynchronous);
        _syncHandle = File.OpenHandle(
            CreateFile("sync", BlockSize * BlockCount), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        _file = FileSystem.FileFromPath(CreateFile("neo", BlockSize * BlockCount))
            .OpenRandomAccess(new FileOpenOptions { Access = FileOpenAccess.ReadWrite, Sharing = FileSharing.None })
            .GetAwaiter().GetResult();
    }

    protected override void Release()
    {
        _asyncHandle.Dispose();
        _syncHandle.Dispose();
        _file.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    [BenchmarkCategory("Read"), Benchmark(Baseline = true, Description = ".NET, async", OperationsPerInvoke = Operations)]
    public async Task<long> DotNetRead()
    {
        long total = 0;
        foreach (var offset in _offsets)
        {
            total += await RandomAccess.ReadAsync(_asyncHandle, _buffer, offset);
        }

        return total;
    }

    [BenchmarkCategory("Read"), Benchmark(Description = ".NET, sync", OperationsPerInvoke = Operations)]
    public long DotNetReadSync()
    {
        long total = 0;
        foreach (var offset in _offsets)
        {
            total += RandomAccess.Read(_syncHandle, _buffer, offset);
        }

        return total;
    }

    [BenchmarkCategory("Read"), Benchmark(Description = "FileSystemNeo", OperationsPerInvoke = Operations)]
    public async Task<long> NeoRead()
    {
        long total = 0;
        foreach (var offset in _offsets)
        {
            total += await _file.Read(_buffer, offset);
        }

        return total;
    }

    [BenchmarkCategory("Write"), Benchmark(Baseline = true, Description = ".NET, async", OperationsPerInvoke = Operations)]
    public async Task DotNetWrite()
    {
        foreach (var offset in _offsets)
        {
            await RandomAccess.WriteAsync(_asyncHandle, _buffer, offset);
        }
    }

    [BenchmarkCategory("Write"), Benchmark(Description = ".NET, sync", OperationsPerInvoke = Operations)]
    public void DotNetWriteSync()
    {
        foreach (var offset in _offsets)
        {
            RandomAccess.Write(_syncHandle, _buffer, offset);
        }
    }

    [BenchmarkCategory("Write"), Benchmark(Description = "FileSystemNeo", OperationsPerInvoke = Operations)]
    public async Task NeoWrite()
    {
        foreach (var offset in _offsets)
        {
            await _file.Write(_buffer, offset);
        }
    }
}
