using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Tests;

[Arguments(FileSystemKind.Native)]
[Arguments(FileSystemKind.InMemory)]
[Arguments(FileSystemKind.Overlay)]
public class ContentTests(FileSystemKind kind) : FileSystemTest(kind)
{
    private IFile File => Temp.File("file");

    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(100_000)]
    public async Task Bytes_survive_a_round_trip(int length)
    {
        var content = new byte[length];
        new Random(length).NextBytes(content);
        await File.WriteAllBytes(new byte[length + 10]);
        await File.WriteAllBytes(content);
        (await File.ReadAllBytes()).Should().Equal(content);
        await File.AppendAllBytes(content);
        (await File.ReadAllBytes()).Should().Equal([.. content, .. content]);
    }

    [Test]
    public async Task Text_is_UTF8_without_a_byte_order_mark()
    {
        await File.WriteAllText("héllo");
        (await File.ReadAllBytes()).Should().Equal("héllo"u8.ToArray());
        await File.AppendAllText(" wörld");
        (await File.ReadAllText()).Should().Be("héllo wörld");
        await File.WriteAllText(null);
        (await File.Size()).Should().Be(0);
    }

    [Test]
    public async Task Byte_order_mark_is_written_once_and_recognized()
    {
        await File.AppendAllText("a", Encoding.Unicode);
        await File.AppendAllText("b", Encoding.Unicode);
        (await File.ReadAllBytes()).Should().Equal(0xFF, 0xFE, (byte)'a', 0, (byte)'b', 0);
        (await File.ReadAllText()).Should().Be("ab");
    }

    [Test]
    public async Task Lines_survive_a_round_trip()
    {
        var lines = Enumerable.Range(0, 5000).Select(i => $"line {i}").ToList();
        await File.WriteAllLines(lines);
        (await File.ReadLines().ToListAsync()).Should().Equal(lines);
        (await File.ReadAllText()).Should().EndWith("line 4999" + Environment.NewLine);
        await File.AppendAllLines(["last"]);
        (await File.ReadLines().LastAsync()).Should().Be("last");
        await File.WriteAllText("a\r\nb\n\nc");
        (await File.ReadLines().ToListAsync()).Should().Equal("a", "b", "", "c");
    }

    [Test]
    public async Task Leaving_the_lines_early_closes_the_file()
    {
        await File.WriteAllLines(["a", "b"]);
        await foreach (var _ in File.ReadLines())
        {
            break;
        }

        await (await File.OpenWrite()).DisposeAsync();
    }
}
