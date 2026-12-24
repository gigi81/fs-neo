using FileSystemNeo.Abstractions;
using FileSystemNeo.Native;
using FileSystemNeo.Virtual;

namespace FileSystemNeo;

/// <summary>A filesystem whose changes are kept in memory, on top of another one that is never modified.</summary>
/// <remarks>
/// The tree in memory only contains what changed, along with the directories that lead there. Nodes know where they come
/// from in the lower filesystem, so that moving and copying never needs to read anything.
/// </remarks>
public abstract class VirtualFileSystem : BaseFileSystem
{
    private const UnixPermissions DefaultFilePermissions = (UnixPermissions)0x1A4; // 0644
    private const UnixPermissions DefaultDirectoryPermissions = (UnixPermissions)0x1ED; // 0755

    private static readonly FileOpenOptions ForReading = new();

    private readonly BaseFileSystem? _lower;
    private readonly Dictionary<string, VirtualDirectory> _roots = [];

    /// <summary>
    /// The files of the lower filesystem that are open without being part of the tree, by path. They have to be shared
    /// for the locks to work.
    /// </summary>
    private readonly Dictionary<string, VirtualFile> _openLowerFiles;

    /// <summary>Protects the structure of the tree and the locks on the files.</summary>
    private readonly Lock _sync = new();

    private protected VirtualFileSystem(BaseFileSystem? lower)
    {
        _lower = lower;
        _openLowerFiles = new Dictionary<string, VirtualFile>(lower?.NameComparer);
    }

    internal override IReadOnlyList<string> GetRootPaths() => _lower?.GetRootPaths() ?? [RootPath];

    internal override string? ReadLink(string path)
    {
        lock (_sync)
        {
            return Locate(path, followLast: false).Node is { Kind: EntryKind.Link } link ? GetTarget(link) : null;
        }
    }

    internal override EntryStat? Stat(string path, bool followLinks)
    {
        lock (_sync)
        {
            if (Locate(path, followLinks).Node is not { } node)
            {
                return null;
            }

            long? size = null;
            if (node is VirtualFile file)
            {
                lock (file.Gate)
                {
                    size = file.Content?.Length;
                }
            }

            var lower = node.LowerPath is not null ? _lower!.Stat(node.LowerPath, followLinks: false) : null;
            if (lower is null && size is null && node is not (VirtualDirectory or VirtualLink))
            {
                return null; // It disappeared from the lower filesystem.
            }

            var modified = node.Modified ?? lower?.Modified ?? DateTimeOffset.UnixEpoch;
            return new EntryStat(
                node.Kind,
                size ?? lower?.Size ?? (node as VirtualLink)?.Target.Length ?? 0,
                modified,
                node.Accessed ?? lower?.Accessed ?? modified,
                node.Created ?? lower?.Created)
            {
                Attributes = node.Attributes ?? lower?.Attributes ?? 0,
                Permissions = node.Permissions ?? lower?.Permissions,
                UserId = lower?.UserId,
                GroupId = lower?.GroupId,
                LinkCount = 1, // Changes made through one of the names are not visible through the others.
                Id = node.Id ?? lower?.Id,
            };
        }
    }

    internal override void SetTimes(string path, DateTimeOffset? modified, DateTimeOffset? accessed, DateTimeOffset? created) =>
        Change(
            path,
            node =>
            {
                node.Modified = modified?.ToUniversalTime() ?? node.Modified;
                node.Accessed = accessed?.ToUniversalTime() ?? node.Accessed;
                node.Created = created?.ToUniversalTime() ?? node.Created;
            });

    internal override void SetPermissions(string path, UnixPermissions permissions)
    {
        if (!HasPermissions)
        {
            throw NotSupported(path, "permissions");
        }

        Change(path, node => node.Permissions = permissions);
    }

    internal override void SetAttributes(string path, FileSystemAttributes attributes) =>
        Change(path, node => node.Attributes = attributes);

    internal override void CreateSymbolicLink(string path, string target, bool isDirectory) =>
        Add(path, () => WithCurrentTime(new VirtualLink(target)));

    internal override void CreateNewDirectory(string path, UnixPermissions? permissions) =>
        Add(path, () => CreateDirectory(permissions));

    internal override void PrepareTempDirectory() => CreateDirectory(TempPath);

    internal override NativeFile OpenFile(string path, FileOpenOptions options)
    {
        lock (_sync)
        {
            var location = LocateReachable(path, followLast: options.Mode != FileOpenMode.CreateNew);
            switch (location.Node)
            {
                case null when options.Mode is FileOpenMode.Open or FileOpenMode.Truncate:
                    throw NotFound(path);
                case null:
                    var created = CreateFile(options.CreatePermissions);
                    Attach(location);
                    Put(location.Parent, location.Name!, created);
                    return Open(created, path, options);
                case not null when options.Mode == FileOpenMode.CreateNew:
                    throw AlreadyExists(path);
                case VirtualFile file:
                    if (options.Access.HasFlag(FileOpenAccess.Write))
                    {
                        // Whoever is reading it must see the changes, and find the locks.
                        Pin(location);
                    }

                    return Open(file, path, options);
                case VirtualSpecialNode special:
                    return options.Access == FileOpenAccess.Read
                        ? _lower!.OpenFile(special.LowerPath!, ForReading) // Whatever happens, nothing must be created there.
                        : throw ChangingSpecialFile(path);
                default:
                    throw IsADirectory(path);
            }
        }
    }

    internal void Close(VirtualFile file, bool exclusive)
    {
        lock (_sync)
        {
            file.Unlock(exclusive);
            if (!file.IsOpen && !file.IsAttached)
            {
                Forget(file);
            }
        }
    }

    internal override void DeleteFile(string path)
    {
        lock (_sync)
        {
            var location = LocateReachable(path, followLast: false);
            switch (location.Node)
            {
                case null:
                    return;
                case VirtualDirectory:
                    throw IsADirectory(path);
                default:
                    Remove(location);
                    break;
            }
        }
    }

    internal override void CopyFile(string source, string destination, bool overwrite, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            var from = LocateReachable(source, followLast: true);
            var file = GetFileToCopy(from, source);
            Pin(from);

            var to = LocateReachable(destination, followLast: overwrite);
            if (to.Node is not null)
            {
                if (!overwrite)
                {
                    throw AlreadyExists(destination);
                }

                if (GetFileToCopy(to, destination) is var existing && ReferenceEquals(existing, file))
                {
                    throw SameFile(destination);
                }

                if (!existing.CanLock(exclusive: true))
                {
                    throw InUse(destination);
                }
            }

            if (NeedsLower(file))
            {
                // Its content is not needed now, but better to know immediately if it is not accessible.
                _lower!.OpenFile(file.LowerPath!, ForReading).Dispose();
            }

            Attach(to);
            Put(to.Parent, GetExistingName(to.Parent, to.Name!), file.Copy());
        }
    }

    internal override void Move(
        string source, string destination, bool isDirectory, bool overwrite, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            var from = LocateReachable(source, followLast: false);
            var node = from.Node ?? throw NotFound(source);
            Pin(from);

            var to = LocateReachable(destination, followLast: false);
            if (ReferenceEquals(to.Node, node) && to.Name != from.Name)
            {
                // Only the case of the name changes.
            }
            else if (to.Node is not null && !overwrite)
            {
                throw AlreadyExists(destination);
            }
            else if (to.Node is VirtualDirectory)
            {
                throw IsADirectory(destination);
            }
            else if (to.Directories.Any(directory => ReferenceEquals(directory.Node, node)))
            {
                throw new FileSystemException(
                    FileSystemError.Unknown, $"A directory cannot be moved inside itself: '{destination}'.", destination);
            }

            Attach(to);
            Remove(from);
            Put(to.Parent, to.Name!, node);
        }
    }

    internal override DirectoryReader OpenDirectory(string path)
    {
        lock (_sync)
        {
            return LocateReachable(path, followLast: true).Node switch
            {
                null => throw NotFound(path),
                VirtualDirectory directory => OpenDirectory(directory),
                _ => throw NotADirectory(path),
            };
        }
    }

    internal override void CreateDirectory(string path)
    {
        lock (_sync)
        {
            if (Locate(path, followLast: true).Node is VirtualDirectory)
            {
                return;
            }

            if (Locate(path, followLast: false).Failure == FileSystemError.NotFound && GetParentPath(path) is { } parent)
            {
                CreateDirectory(parent);
            }

            CreateNewDirectory(path, null);
        }
    }

    internal override void DeleteDirectory(string path, bool recursive, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            var location = LocateReachable(path, followLast: false);
            switch (location.Node)
            {
                case null:
                    throw NotFound(path);
                case VirtualDirectory directory:
                    if (!recursive && !IsEmpty(directory))
                    {
                        throw new FileSystemException(
                            FileSystemError.DirectoryNotEmpty, $"The directory is not empty: '{path}'.", path);
                    }

                    break;
                case { Kind: EntryKind.Link }:
                    // Delete the link, but only if it is a link to a directory.
                    switch (Locate(path, followLast: true).Node)
                    {
                        case null:
                            throw NotFound(path);
                        case not VirtualDirectory:
                            throw NotADirectory(path);
                    }

                    break;
                default:
                    throw NotADirectory(path);
            }

            // The content goes with it: there is no need to delete it piece by piece.
            Remove(location);
        }
    }

    private protected VirtualDirectory AddRoot(string path, string? lowerPath)
    {
        var root = new VirtualDirectory(lowerPath, NameComparer) { IsAttached = true };
        if (lowerPath is null)
        {
            WithCurrentTime(root).Permissions = HasPermissions ? DefaultDirectoryPermissions : null;
        }

        _roots.Add(path, root);
        return root;
    }

    private static bool NeedsLower(VirtualFile file)
    {
        lock (file.Gate)
        {
            return file.Content is null or { NeedsLower: true };
        }
    }

    /// <summary>Adds something new to the tree, or fails if there is already something.</summary>
    private void Add(string path, Func<VirtualNode> create)
    {
        lock (_sync)
        {
            var location = LocateReachable(path, followLast: false);
            if (location.Node is not null)
            {
                throw AlreadyExists(path);
            }

            Attach(location);
            Put(location.Parent, location.Name!, create());
        }
    }

    /// <summary>Changes the metadata of an entry.</summary>
    private void Change(string path, Action<VirtualNode> change)
    {
        lock (_sync)
        {
            var location = LocateReachable(path, followLast: true);
            switch (location.Node)
            {
                case null:
                    throw NotFound(path);
                case VirtualSpecialNode:
                    throw ChangingSpecialFile(path);
                case var node:
                    Pin(location);
                    change(node);
                    break;
            }
        }
    }

    private static T WithCurrentTime<T>(T node)
        where T : VirtualNode
    {
        node.Created = node.Modified = node.Accessed = DateTimeOffset.UtcNow;
        return node;
    }

    private VirtualFile CreateFile(UnixPermissions? permissions) => WithCurrentTime(new VirtualFile(null)
    {
        Content = new PagedContent(),
        Permissions = HasPermissions ? permissions ?? DefaultFilePermissions : null,
    });

    private VirtualDirectory CreateDirectory(UnixPermissions? permissions) =>
        WithCurrentTime(new VirtualDirectory(null, NameComparer)
        {
            Permissions = HasPermissions ? permissions ?? DefaultDirectoryPermissions : null,
        });

    private static VirtualFile GetFileToCopy(VirtualLocation location, string path) => location.Node switch
    {
        null => throw NotFound(path),
        VirtualDirectory => throw IsADirectory(path),
        VirtualFile file => file.CanLock(exclusive: false) ? file : throw InUse(path),
        _ => throw ChangingSpecialFile(path),
    };

    private static FileSystemException ChangingSpecialFile(string path) =>
        new(FileSystemError.NotSupported, $"Special files can only be read, moved or deleted: '{path}'.", path);

    private VirtualOpenFile Open(VirtualFile file, string path, FileOpenOptions options)
    {
        var exclusive = options.Sharing == FileSharing.None;
        var truncate = options.Mode is FileOpenMode.Create or FileOpenMode.Truncate;
        if (!file.CanLock(exclusive))
        {
            throw InUse(path);
        }

        lock (file.Gate)
        {
            NativeFile? lower = null;
            if (NeedsLower(file))
            {
                if (!truncate)
                {
                    lower = _lower!.OpenFile(file.LowerPath!, ForReading);
                }

                if (options.Access.HasFlag(FileOpenAccess.Write))
                {
                    // It will not be possible to get it from there anymore.
                    file.Created ??= _lower!.Stat(file.LowerPath!, followLinks: false)?.Created;
                }
            }

            if (truncate)
            {
                file.Content = new PagedContent();
                file.Modified = DateTimeOffset.UtcNow;
            }

            file.Lock(exclusive);
            if (!file.IsAttached)
            {
                _openLowerFiles[file.LowerPath!] = file;
            }

            return new VirtualOpenFile(this, file, lower, exclusive, options.Mode == FileOpenMode.Append);
        }
    }

    private VirtualDirectoryReader OpenDirectory(VirtualDirectory directory)
    {
        DirectoryReader? lower = null;
        if (directory.LowerPath is not null)
        {
            try
            {
                lower = _lower!.OpenDirectory(directory.LowerPath);
            }
            catch (FileSystemException e) when (e.Error == FileSystemError.NotFound && directory.IsAttached)
            {
                // It disappeared from the lower filesystem, but what is in memory is still there.
            }
        }

        return new VirtualDirectoryReader(directory, lower);
    }

    private bool IsEmpty(VirtualDirectory directory)
    {
        using var reader = OpenDirectory(directory);
        return !reader.TryRead(out _);
    }

    // Navigation

    /// <summary>Same as <see cref="Locate"/>, but fails if the directory that contains the entry cannot be reached.</summary>
    private VirtualLocation LocateReachable(string path, bool followLast)
    {
        var location = Locate(path, followLast);
        return location.Failure switch
        {
            null => location,
            FileSystemError.NotADirectory => throw NotADirectory(path),
            FileSystemError.InvalidPath => throw new FileSystemException(
                FileSystemError.InvalidPath, $"There are too many symbolic links: '{path}'.", path),
            _ => throw NotFound(path),
        };
    }

    /// <summary>
    /// Walks a path. The links are resolved here rather than by the lower filesystem, since they can lead to something
    /// that has changes in memory.
    /// </summary>
    private VirtualLocation Locate(string path, bool followLast)
    {
        const int MaxLinks = 40;

        var links = 0;
        var directories = new List<(string Name, VirtualDirectory Node)>();
        var pending = new Stack<string>();
        if (!Start(path))
        {
            return VirtualLocation.Unreachable(FileSystemError.NotFound);
        }

        while (pending.TryPop(out var name))
        {
            if (name == "..")
            {
                if (directories.Count > 1)
                {
                    directories.RemoveAt(directories.Count - 1);
                }

                continue;
            }

            var node = GetChild(directories[^1].Node, name);
            var isLast = pending.Count == 0;
            if (node is { Kind: EntryKind.Link } && (!isLast || followLast))
            {
                if (++links > MaxLinks)
                {
                    return VirtualLocation.Unreachable(FileSystemError.InvalidPath);
                }

                if (GetTarget(node) is not { } target || !Start(target))
                {
                    return VirtualLocation.Unreachable(FileSystemError.NotFound);
                }
            }
            else if (isLast)
            {
                return new VirtualLocation(directories, name, node);
            }
            else if (node is VirtualDirectory directory)
            {
                directories.Add((name, directory));
            }
            else
            {
                return VirtualLocation.Unreachable(node is null ? FileSystemError.NotFound : FileSystemError.NotADirectory);
            }
        }

        return new VirtualLocation(directories, null, directories[^1].Node);

        bool Start(string from)
        {
            string? root;
            string[] names;
            try
            {
                (root, names) = Split(from);
            }
            catch (ArgumentException)
            {
                return false; // Links can contain anything.
            }

            if (root is "")
            {
                directories.RemoveRange(1, directories.Count - 1);
            }
            else if (root is not null)
            {
                if (GetRoot(root) is not { } directory)
                {
                    return false;
                }

                directories.Clear();
                directories.Add((root, directory));
            }

            for (var i = names.Length - 1; i >= 0; i--)
            {
                pending.Push(names[i]);
            }

            return true;
        }
    }

    private string? GetTarget(VirtualNode link) => link is VirtualLink { Target: var target } ? target : _lower!.ReadLink(link.LowerPath!);

    private VirtualDirectory? GetRoot(string path)
    {
        // Drive letters and the names of servers are not case-sensitive.
        var key = path.ToUpperInvariant();
        if (_roots.TryGetValue(key, out var root))
        {
            return root;
        }

        return _lower is not null && _lower.IsDirectory(path) ? AddRoot(key, path) : null;
    }

    private VirtualNode? GetChild(VirtualDirectory directory, string name)
    {
        if (directory.Changes.TryGetValue(name, out var changed))
        {
            return changed;
        }

        if (directory.LowerPath is null)
        {
            return null;
        }

        var path = _lower!.Combine(directory.LowerPath, name);
        if (_openLowerFiles.TryGetValue(path, out var open))
        {
            return open;
        }

        return _lower.Stat(path, followLinks: false)?.Kind switch
        {
            null => null,
            EntryKind.Directory => new VirtualDirectory(path, NameComparer),
            EntryKind.File => new VirtualFile(path),
            var kind => new VirtualSpecialNode(path, kind.Value),
        };
    }

    // Changes to the tree

    /// <summary>Makes sure that the directories that lead to a location, at least, are part of the tree.</summary>
    private void Attach(VirtualLocation location)
    {
        for (var i = 1; i < location.Directories.Count; i++)
        {
            Attach(location.Directories[i - 1].Node, location.Directories[i].Name, location.Directories[i].Node);
        }
    }

    /// <summary>Makes sure that an entry is part of the tree.</summary>
    private void Pin(VirtualLocation location)
    {
        Attach(location);
        if (location.Name is not null)
        {
            Attach(location.Parent, location.Name, location.Node!);
        }
    }

    private void Attach(VirtualDirectory parent, string name, VirtualNode node)
    {
        if (!node.IsAttached)
        {
            parent.Changes.Add(GetExistingName(parent, name), node);
            SetAttached(node);
        }
    }

    private void Put(VirtualDirectory parent, string name, VirtualNode? node)
    {
        parent.Changes.Remove(name); // Or a different case in the name would not be noticed.
        parent.Changes.Add(name, node);
        parent.Modified = DateTimeOffset.UtcNow;
        if (node is not null)
        {
            SetAttached(node);
        }
    }

    private void Remove(VirtualLocation location)
    {
        Attach(location);
        if (location.Parent.LowerPath is not null)
        {
            Put(location.Parent, location.Name!, null);
        }
        else
        {
            location.Parent.Changes.Remove(location.Name!);
            location.Parent.Modified = DateTimeOffset.UtcNow;
        }
    }

    private void SetAttached(VirtualNode node)
    {
        node.IsAttached = true;
        if (node is VirtualFile file)
        {
            Forget(file);
        }
    }

    private void Forget(VirtualFile file)
    {
        if (file.LowerPath is not null && _openLowerFiles.TryGetValue(file.LowerPath, out var open) && ReferenceEquals(open, file))
        {
            _openLowerFiles.Remove(file.LowerPath);
        }
    }

    /// <summary>Gets the name of an entry with its actual case, on filesystems where it can be different.</summary>
    private string GetExistingName(VirtualDirectory directory, string name)
    {
        if (ReferenceEquals(NameComparer, StringComparer.Ordinal))
        {
            return name;
        }

        try
        {
            using var reader = OpenDirectory(directory);
            while (reader.TryRead(out var entry))
            {
                if (NameComparer.Equals(entry.Name, name))
                {
                    return entry.Name;
                }
            }
        }
        catch (FileSystemException)
        {
            // Some directories can be traversed but not listed. The case of the name is not worth a failure.
        }

        return name;
    }
}
