using FileSystemNeo.Abstractions;

namespace FileSystemNeo;

/// <summary>
/// Gives access to the files of another filesystem, but keeps every change in memory: the other filesystem is only read.
/// </summary>
/// <remarks>
/// <para>
/// What was not changed here is read from the other filesystem when needed, not when creating the overlay. If somebody
/// else modifies it in the meantime, the modifications are visible, except where changes made here hide them. Files that
/// were only partly overwritten here must not be modified there, or the result is a mix of the two.
/// </para>
/// <para>
/// Permissions only matter for reading, and only those of the other filesystem: changes made here have no effect. A change
/// made here to a file with several names (hard links) is only visible through the name that was used.
/// </para>
/// <para>
/// Devices, pipes and the like cannot be written to, as that would have effects
/// outside of the overlay. While a file is open here, it is locked for reading in the other filesystem.
/// </para>
/// </remarks>
public sealed class OverlayFileSystem : VirtualFileSystem
{
    private readonly BaseFileSystem _lower;

    /// <summary>Creates an overlay without any change on top of the filesystem of the current OS.</summary>
    public OverlayFileSystem()
        : this(NativeFileSystem.Current)
    {
    }

    /// <summary>Creates an overlay without any change.</summary>
    /// <param name="lower">The filesystem to read from.</param>
    public OverlayFileSystem(BaseFileSystem lower)
        : base(lower ?? throw new ArgumentNullException(nameof(lower))) => _lower = lower;

    internal override string RootPath => _lower.RootPath;

    internal override string TempPath => _lower.TempPath;

    internal override string Separators => _lower.Separators;

    internal override bool HasPermissions => _lower.HasPermissions;

    internal override FileSystemAttributes StoredAttributes => _lower.StoredAttributes;

    internal override StringComparer NameComparer => _lower.NameComparer;

    internal override (string? Root, string[] Names) Split(string path) => _lower.Split(path);

    internal override string ResolvePath(string path) => _lower.ResolvePath(path);

    internal override string? GetParentPath(string path) => _lower.GetParentPath(path);

    internal override string GetName(string path) => _lower.GetName(path);

    internal override string Combine(string directory, string name) => _lower.Combine(directory, name);

    internal override void ValidateName(string name) => _lower.ValidateName(name);
}
