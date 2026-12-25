using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Entries;

/// <summary>Turns the progress of each file into the one of the whole copy.</summary>
/// <param name="target">Who to tell.</param>
/// <param name="totals">What there is to copy, or <see langword="null"/> if nobody asked to know.</param>
internal sealed class TreeProgress(IProgress<CopyProgress> target, (long Bytes, long Files)? totals) : IProgress<CopyProgress>
{
    private long _bytes;
    private long _files;

    /// <summary>Called while a file is being copied.</summary>
    public void Report(CopyProgress value) => Send(value.Entry, _bytes + value.BytesCopied);

    /// <summary>To be called after every file, whatever happened to it.</summary>
    /// <param name="entry">The file.</param>
    /// <param name="size">The size that it had when its directory was listed.</param>
    public void Complete(IFileSystemEntry entry, long size)
    {
        _bytes += size;
        _files++;
        Send(entry, _bytes);
    }

    private void Send(IFileSystemEntry entry, long bytes) =>
        target.Report(totals is { } total
            ? new CopyProgress(entry, bytes, Math.Max(total.Bytes, bytes), _files, Math.Max(total.Files, _files))
            : new CopyProgress(entry, bytes, null, _files, null));
}
