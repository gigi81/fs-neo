namespace FileSystemNeo.Abstractions;

/// <summary>How far a copy, or a move that has to copy, has gone.</summary>
/// <param name="Entry">What is being copied, or was just copied: something inside the source, or the source itself.</param>
/// <param name="BytesCopied">How many bytes were dealt with so far, including those of what was skipped.</param>
/// <param name="TotalBytes">How many there were at the beginning. Files that change in the meantime can make it inexact.</param>
/// <param name="FilesCopied">How many files and links were dealt with so far, including those that were skipped.</param>
/// <param name="TotalFiles">How many there were at the beginning.</param>
public readonly record struct CopyProgress(
    IFileSystemEntry Entry, long BytesCopied, long TotalBytes, long FilesCopied, long TotalFiles)
{
    /// <summary>From 0 to 1: the part of the bytes, or of the files if they are all empty, that was dealt with.</summary>
    public double Fraction =>
        TotalBytes > 0 ? Math.Min(1, (double)BytesCopied / TotalBytes)
        : TotalFiles > 0 ? Math.Min(1, (double)FilesCopied / TotalFiles)
        : 1;
}
