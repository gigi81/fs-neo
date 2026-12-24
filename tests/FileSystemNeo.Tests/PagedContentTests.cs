using FileSystemNeo.Abstractions;
using FileSystemNeo.Virtual;

namespace FileSystemNeo.Tests;

public class PagedContentTests
{
    private readonly InMemoryFileSystem _lower = new();

    /// <summary>Compares with an array after each random operation, starting from a lower file of different sizes.</summary>
    [Test]
    [Arguments(0)]
    [Arguments(5000)]
    [Arguments(8192)]
    [Arguments(100_000)]
    public async Task Random_operations_give_the_same_result_as_an_array(int lowerLength)
    {
        var random = new Random(lowerLength);
        var expected = new byte[lowerLength];
        random.NextBytes(expected);
        await using (var stream = await _lower.FileFromPath("/lower").OpenWrite())
        {
            await stream.WriteAsync(expected);
        }

        using var lower = _lower.OpenFile("/lower", new FileOpenOptions());
        var content = new PagedContent(lowerLength);
        for (var i = 0; i < 1000; i++)
        {
            if (random.Next(5) == 0)
            {
                var length = random.Next(120_000);
                content.SetLength(length);
                Array.Resize(ref expected, length);
            }
            else
            {
                var data = new byte[random.Next(20_000)];
                random.NextBytes(data);
                var offset = random.Next(120_000);
                content.Write(data, offset, lower);
                if (data.Length > 0 && offset + data.Length > expected.Length)
                {
                    Array.Resize(ref expected, offset + data.Length);
                }

                data.CopyTo(expected.AsSpan(Math.Min(offset, expected.Length)));
            }

            if (random.Next(50) == 0)
            {
                content = content.Copy();
            }

            content.Length.Should().Be(expected.Length);
            var start = random.Next(expected.Length + 1);
            var actual = new byte[expected.Length - start + 10];
            content.Read(actual, start, lower).Should().Be(expected.Length - start);
            actual.AsSpan(0, expected.Length - start).SequenceEqual(expected.AsSpan(start)).Should().BeTrue("of step {0}", i);
        }
    }
}
