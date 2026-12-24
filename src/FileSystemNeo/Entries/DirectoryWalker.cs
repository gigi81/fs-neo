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

    /// <summary>Whether there is nothing left to list.</summary>
    public bool IsFinished { get; private set; }

    /// <summary>Gets the next entry that matches the pattern, blocking the caller.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <param name="deadline">
    /// When to stop looking, as a value of <see cref="Environment.TickCount64"/>. The next call continues from there.
    /// </param>
    /// <returns><see langword="false"/> if there are no more entries, or none was found in time.</returns>
    public bool TryRead(out WalkedEntry entry, CancellationToken cancellationToken, long deadline = long.MaxValue)
    {
        entry = default;
        while (_reader is not null || TryOpenNext(cancellationToken))
        {
            while (true)
            {
                // Before reading, so that nothing is lost.
                cancellationToken.ThrowIfCancellationRequested();
                if (Environment.TickCount64 >= deadline)
                {
                    return false;
                }

                if (!_reader!.TryRead(out var listed))
                {
                    break;
                }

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

        IsFinished = true;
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
