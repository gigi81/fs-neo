using FileSystemNeo.Abstractions;
using FileSystemNeo.Unix;

namespace FileSystemNeo;

/// <summary>A filesystem that only exists in memory. Every instance is independent and starts empty.</summary>
/// <remarks>
/// It works in the same way on every OS: there is a single root, <c>/</c>, which is also the current directory, and names
/// are case-sensitive. Operations complete synchronously. Permissions are remembered, but have no effect. The directory for
/// temporary files, <c>/tmp</c>, is only created when needed.
/// </remarks>
public sealed class InMemoryFileSystem : VirtualFileSystem
{
    /// <summary>Creates an empty filesystem.</summary>
    public InMemoryFileSystem()
        : base(null) => AddRoot(UnixPath.Root, null);

    internal override string RootPath => UnixPath.Root;

    internal override string TempPath => "/tmp";

    internal override string Separators => UnixPath.Separators;

    internal override bool HasPermissions => true;

    internal override FileSystemAttributes StoredAttributes => FileSystemAttributes.None;

    internal override StringComparer NameComparer => StringComparer.Ordinal;

    internal override (string? Root, string[] Names) Split(string path) => UnixPath.Split(path);

    internal override string ResolvePath(string path) => UnixPath.Resolve(path, () => UnixPath.Root);

    internal override string? GetParentPath(string path) => UnixPath.GetParent(path);

    internal override string GetName(string path) => UnixPath.GetName(path);

    internal override string Combine(string directory, string name) => UnixPath.Combine(directory, name);

    internal override void ValidateName(string name) => UnixPath.ValidateName(name);

    // There is nothing to wait for, so there is no need for another thread.
    internal override ValueTask<TResult> Run<TState, TResult>(
        TState state, Func<TState, TResult> operation, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled<TResult>(cancellationToken);
        }

        try
        {
            return ValueTask.FromResult(operation(state));
        }
        catch (OperationCanceledException e) when (e.CancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled<TResult>(e.CancellationToken);
        }
        catch (Exception e)
        {
            return ValueTask.FromException<TResult>(e);
        }
    }
}
