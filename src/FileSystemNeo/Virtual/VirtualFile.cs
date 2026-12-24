using FileSystemNeo.Native;

namespace FileSystemNeo.Virtual;

internal sealed class VirtualFile(string? lowerPath) : VirtualNode(lowerPath)
{
    private int _readers;
    private bool _isExclusive;

    public override EntryKind Kind => EntryKind.File;

    /// <summary>To be held while using <see cref="Content"/>.</summary>
    public Lock Gate { get; } = new();

    /// <summary>The content, or <see langword="null"/> if it is still the one of the lower file.</summary>
    public PagedContent? Content { get; set; }

    public bool IsOpen => _isExclusive || _readers > 0;

    /// <summary>Applies the same rules as the real filesystems: either one user, or many that agree to share.</summary>
    public bool CanLock(bool exclusive) => !_isExclusive && (!exclusive || _readers == 0);

    public void Lock(bool exclusive)
    {
        if (exclusive)
        {
            _isExclusive = true;
        }
        else
        {
            _readers++;
        }
    }

    public void Unlock(bool exclusive)
    {
        if (exclusive)
        {
            _isExclusive = false;
        }
        else
        {
            _readers--;
        }
    }

    /// <summary>Creates an independent copy. What is only in the lower file is not read, but shared.</summary>
    public VirtualFile Copy()
    {
        lock (Gate)
        {
            return new VirtualFile(LowerPath)
            {
                Content = Content?.Copy(),
                Created = DateTimeOffset.UtcNow,
                Modified = Modified,
                Accessed = Accessed,
                Permissions = Permissions,
                Attributes = Attributes,
                Id = CreateId(),
            };
        }
    }
}
