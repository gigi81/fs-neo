using FileSystemNeo.Native;

namespace FileSystemNeo.Virtual;

/// <summary>
/// The content of a file, divided in pages that only take memory once they are written. The others come from the lower
/// file, up to the length it had, and are made of zeros after that.
/// </summary>
/// <remarks>Not thread safe.</remarks>
internal sealed class PagedContent
{
    // A compromise between the waste for small files and the overhead for the big ones.
    private const int PageSize = 8 * 1024;

    private readonly Dictionary<long, byte[]> _pages;
    private long _lowerLength;

    /// <param name="lowerLength">The length of the lower file, or zero to start with an empty file.</param>
    public PagedContent(long lowerLength = 0)
        : this([], lowerLength) => Length = lowerLength;

    private PagedContent(Dictionary<long, byte[]> pages, long lowerLength)
    {
        _pages = pages;
        _lowerLength = lowerLength;
    }

    public long Length { get; private set; }

    /// <summary>Whether some of the content may still have to be read from the lower file. Once false, it stays so.</summary>
    public bool NeedsLower => _lowerLength > 0;

    public int Read(Span<byte> buffer, long offset, NativeFile? lower)
    {
        if (offset >= Length)
        {
            return 0;
        }

        buffer = buffer[..(int)Math.Min(buffer.Length, Length - offset)];
        for (var rest = buffer; !rest.IsEmpty;)
        {
            var (index, start) = Math.DivRem(offset, PageSize);
            var count = (int)Math.Min(rest.Length, PageSize - start);
            if (_pages.TryGetValue(index, out var page))
            {
                page.AsSpan((int)start, count).CopyTo(rest);
            }
            else
            {
                ReadLower(rest[..count], offset, lower);
            }

            rest = rest[count..];
            offset += count;
        }

        return buffer.Length;
    }

    public void Write(ReadOnlySpan<byte> buffer, long offset, NativeFile? lower)
    {
        while (!buffer.IsEmpty)
        {
            var (index, start) = Math.DivRem(offset, PageSize);
            var count = (int)Math.Min(buffer.Length, PageSize - start);
            if (!_pages.TryGetValue(index, out var page))
            {
                page = new byte[PageSize];
                if (count < PageSize)
                {
                    ReadLower(page, index * PageSize, lower);
                }

                _pages.Add(index, page);
            }

            buffer[..count].CopyTo(page.AsSpan((int)start));
            buffer = buffer[count..];
            offset += count;
            Length = Math.Max(Length, offset);
        }
    }

    public void SetLength(long length)
    {
        if (length < Length)
        {
            // Nothing must be left behind, or it would reappear if the file grows again.
            foreach (var index in _pages.Keys.Where(index => index * PageSize >= length).ToList())
            {
                _pages.Remove(index);
            }

            var (last, start) = Math.DivRem(length, PageSize);
            if (_pages.TryGetValue(last, out var page))
            {
                page.AsSpan((int)start).Clear();
            }

            _lowerLength = Math.Min(_lowerLength, length);
        }

        Length = length;
    }

    public PagedContent Copy() =>
        new(_pages.ToDictionary(page => page.Key, page => page.Value.AsSpan().ToArray()), _lowerLength) { Length = Length };

    private void ReadLower(Span<byte> buffer, long offset, NativeFile? lower)
    {
        var available = (int)Math.Clamp(_lowerLength - offset, 0, buffer.Length);
        var done = 0;
        while (done < available && lower!.Read(buffer[done..available], offset + done) is var count and > 0)
        {
            done += count;
        }

        buffer[done..].Clear();
    }
}
