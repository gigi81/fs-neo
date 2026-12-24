using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;

namespace FileSystemNeo.Entries;

/// <summary>Lists a directory and, if asked, what is below it. Not thread safe.</summary>
/// <remarks>Only one directory is open at any time, however deep they are.</remarks>
internal sealed class DirectoryWalker : IDisposable
{
    private readonly BaseFileSystem _fileSystem;
    private readonly ListOptions _options;
    private readonly bool _ignoreCase;
    private readonly Stack<WalkedDirectory> _pending;
    private WalkedDirectory? _current;
    private DirectoryReader? _reader;

    public DirectoryWalker(BaseFileSystem fileSystem, string path, ListOptions options)
    {
        _fileSystem = fileSystem;
        _options = options;
        _ignoreCase = !(options.CaseSensitive ?? ReferenceEquals(fileSystem.NameComparer, StringComparer.Ordinal));
        _pending = new Stack<WalkedDirectory>([new WalkedDirectory(fileSystem, path, null)]);
    }

    /// <summary>Gets the next entry that matches the pattern, blocking the caller.</summary>
    public bool TryRead(out WalkedEntry entry, CancellationToken cancellationToken)
    {
        while (_reader is not null || TryOpenNext(cancellationToken))
        {
            while (_reader!.TryRead(out var listed))
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Names coming from the OS are not validated: they may be unusual, but they are what is there.
                var path = _fileSystem.Combine(_current!.Path, listed.Name);
                var isDirectory = listed.Kind == EntryKind.Directory || (listed.Kind == EntryKind.Link && IsLinkToDirectory(path));
                if (isDirectory && CanEnter(path, listed.Kind))
                {
                    _pending.Push(new WalkedDirectory(_fileSystem, path, _current));
                }

                if (NamePattern.IsMatch(listed.Name, _options.Pattern, _ignoreCase))
                {
                    entry = new WalkedEntry(path, listed.Kind, listed.Size, isDirectory);
                    return true;
                }
            }

            _reader.Dispose();
            _reader = null;
        }

        entry = default;
        return false;
    }

    public void Dispose() => _reader?.Dispose();

    private bool TryOpenNext(CancellationToken cancellationToken)
    {
        while (_pending.TryPop(out _current))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                _reader = _fileSystem.OpenDirectory(_current.Path);
                return true;
            }
            catch (FileSystemException e) when (e.Error == FileSystemError.AccessDenied && _options.IgnoreInaccessible)
            {
            }
            catch (FileSystemException e) when (
                e.Error is FileSystemError.NotFound or FileSystemError.NotADirectory && _current.Depth > 0)
            {
                // Deleted or replaced in the meantime.
            }
        }

        return false;
    }

    private bool CanEnter(string path, EntryKind kind)
    {
        if (!_options.Recursive || _current!.Depth >= _options.MaxDepth)
        {
            return false;
        }

        if (kind != EntryKind.Link)
        {
            return true;
        }

        return _options.FollowLinks
            && _fileSystem.Stat(path, followLinks: true)?.Id is { } target
            && !_current.IsInside(target);
    }

    private bool IsLinkToDirectory(string path)
    {
        try
        {
            return _fileSystem.IsDirectory(path);
        }
        catch (FileSystemException)
        {
            // An inaccessible target must not prevent the other entries from being listed.
            return false;
        }
    }
}
