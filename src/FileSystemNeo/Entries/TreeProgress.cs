using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Entries;

/// <summary>Turns the progress of each file into the one of the whole copy.</summary>
internal sealed class TreeProgress(IProgress<CopyProgress> target, long totalBytes, long totalFiles) : IProgress<CopyProgress>
{
    private long _bytes;
    private long _files;

    /// <summary>Called while a file is being copied.</summary>
    public void Report(CopyProgress value) => Send(value.Entry, _bytes + value.BytesCopied);

    /// <summary>To be called after every file, whatever happened to it.</summary>
    /// <param name="entry">The file.</param>
    /// <param name="size">The size that was counted at the beginning.</param>
    public void Complete(IFileSystemEntry entry, long size)
    {
        _bytes += size;
        _files++;
        Send(entry, _bytes);
    }

    private void Send(IFileSystemEntry entry, long bytes) =>
        target.Report(new CopyProgress(entry, bytes, Math.Max(totalBytes, bytes), _files, Math.Max(totalFiles, _files)));
}
