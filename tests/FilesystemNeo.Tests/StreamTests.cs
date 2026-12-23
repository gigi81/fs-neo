using FilesystemNeo.Abstractions;

namespace FilesystemNeo.Tests;

public class StreamTests : FilesystemTest
{
    private IFile File => Temp.File("file.txt");

    [Test]
    public async Task OpenWrite_replaces_the_content()
    {
        await Write(File, "something long");
        await Write(File, "short");
        (await Read(File)).Should().Be("short");
    }

    [Test]
    public async Task OpenWrite_can_refuse_to_overwrite()
    {
        await using (await File.OpenWrite(overwrite: false))
        {
        }

        await ShouldFail(() => File.OpenWrite(overwrite: false), FileSystemError.AlreadyExists);
    }

    [Test]
    public async Task OpenAppend_always_writes_at_the_end()
    {
        await using var first = await File.OpenAppend();
        await using var second = await File.OpenAppend();
        await first.WriteAsync("1"u8.ToArray());
        await second.WriteAsync("2"u8.ToArray());
        first.Write("3"u8);
        await second.WriteAsync("4"u8.ToArray());
        (await Read(File)).Should().Be("1234");
        first.CanSeek.Should().BeFalse();
        first.Invoking(s => s.Position).Should().Throw<NotSupportedException>();
    }

    [Test]
    public async Task OpenReadWrite_keeps_the_content()
    {
        await Write(File, "0123456789");
        await using (var stream = await File.OpenReadWrite())
        {
            stream.Seek(-7, SeekOrigin.End).Should().Be(3);
            await stream.WriteAsync("abc"u8.ToArray());
            stream.Position.Should().Be(6);
            stream.ReadByte().Should().Be('6');
            stream.SetLength(8);
            stream.Length.Should().Be(8);
        }

        (await Read(File)).Should().Be("012abc67");
    }

    [Test]
    public async Task Synchronous_methods_work_too()
    {
        await using var stream = await File.OpenReadWrite();
        stream.Write("hello"u8);
        stream.Position = 1;
        var buffer = new byte[10];
        stream.Read(buffer.AsSpan()).Should().Be(4);
        buffer.AsSpan(0, 4).SequenceEqual("ello"u8).Should().BeTrue();
        stream.Read(buffer.AsSpan()).Should().Be(0);
    }

    [Test]
    public async Task Writing_past_the_end_fills_with_zeros()
    {
        await using var stream = await File.OpenReadWrite();
        stream.Position = 3;
        await stream.WriteAsync("x"u8.ToArray());
        stream.Position = 0;
        (await ReadAll(stream)).Should().Equal(0, 0, 0, (byte)'x');
    }

    [Test]
    public async Task Offsets_can_exceed_4_GiB()
    {
        const long Offset = 5L << 30;
        await using var stream = await File.OpenReadWrite();
        stream.Position = Offset;
        await stream.WriteAsync("x"u8.ToArray());
        stream.Length.Should().Be(Offset + 1);
        (await File.Size()).Should().Be(Offset + 1);
        stream.Position = Offset;
        stream.ReadByte().Should().Be('x');
    }

    [Test]
    public async Task Streams_only_allow_what_they_were_opened_for()
    {
        await using var write = await File.OpenWrite();
        await using var read = await File.OpenRead();
        (write.CanRead, write.CanWrite, write.CanSeek).Should().Be((false, true, true));
        (read.CanRead, read.CanWrite, read.CanSeek).Should().Be((true, false, true));
        write.Invoking(s => s.ReadByte()).Should().Throw<NotSupportedException>();
        read.Invoking(s => s.WriteByte(1)).Should().Throw<NotSupportedException>();
        read.Invoking(s => s.SetLength(1)).Should().Throw<NotSupportedException>();
    }

    [Test]
    public async Task Disposed_streams_are_unusable()
    {
        var stream = await File.OpenReadWrite();
        await stream.DisposeAsync();
        await stream.DisposeAsync();
        stream.CanRead.Should().BeFalse();
        await stream.Awaiting(s => s.ReadAsync(new byte[1]).AsTask()).Should().ThrowAsync<ObjectDisposedException>();
        stream.Invoking(s => s.WriteByte(1)).Should().Throw<ObjectDisposedException>();
    }

    [Test]
    public async Task Cancelled_reads_and_writes_do_nothing()
    {
        var cancelled = new CancellationToken(canceled: true);
        await using var stream = await File.OpenReadWrite();
        await stream.Awaiting(s => s.WriteAsync(new byte[1], cancelled).AsTask()).Should().ThrowAsync<OperationCanceledException>();
        await stream.Awaiting(s => s.ReadAsync(new byte[1], cancelled).AsTask()).Should().ThrowAsync<OperationCanceledException>();
        (stream.Position, stream.Length).Should().Be((0, 0));
    }

    [Test]
    public async Task Concurrent_streams_are_independent()
    {
        await Parallel.ForAsync(0, 50, async (i, _) =>
        {
            var file = Temp.File($"{i}");
            var content = new byte[100_000];
            new Random(i).NextBytes(content);
            await using (var stream = await file.OpenWrite())
            {
                foreach (var chunk in content.Chunk(7_777))
                {
                    await stream.WriteAsync(chunk);
                }
            }

            await using var read = await file.OpenRead();
            (await ReadAll(read)).AsSpan().SequenceEqual(content).Should().BeTrue();
        });
    }
}
