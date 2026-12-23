namespace FilesystemNeo.Native;

/// <summary>An open directory listing. Not thread safe.</summary>
internal abstract class DirectoryReader : IDisposable
{
    /// <summary>Gets the next entry other than <c>.</c> and <c>..</c>, blocking the caller.</summary>
    public abstract bool TryRead(out ListedEntry entry);

    public abstract void Dispose();
}
