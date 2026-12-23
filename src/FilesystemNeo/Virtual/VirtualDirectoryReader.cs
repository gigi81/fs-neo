using FilesystemNeo.Native;

namespace FilesystemNeo.Virtual;

/// <summary>Lists a directory as it was when it was opened, as far as the changes in memory are concerned.</summary>
internal sealed class VirtualDirectoryReader : DirectoryReader
{
    private readonly HashSet<string> _hidden;
    private readonly Queue<ListedEntry> _entries;
    private readonly DirectoryReader? _lower;

    public VirtualDirectoryReader(VirtualDirectory directory, DirectoryReader? lower)
    {
        _lower = lower;
        _hidden = new HashSet<string>(directory.Changes.Keys, directory.Changes.Comparer);
        _entries = new Queue<ListedEntry>(
            from change in directory.Changes
            where change.Value is not null
            select new ListedEntry(change.Key, change.Value.Kind, null));
    }

    public override bool TryRead(out ListedEntry entry)
    {
        if (_entries.TryDequeue(out entry))
        {
            return true;
        }

        while (_lower?.TryRead(out entry) ?? false)
        {
            if (!_hidden.Contains(entry.Name))
            {
                return true;
            }
        }

        return false;
    }

    public override void Dispose() => _lower?.Dispose();
}
