#pragma warning disable IDE0130 // The folder is only for tidiness, not part of the namespace.
// ReSharper disable once CheckNamespace
namespace FileSystemNeo.Abstractions;
#pragma warning restore IDE0130

/// <summary>What a copy does when there is already a file at the destination.</summary>
public enum ExistingFileAction
{
    /// <summary>Fails with <see cref="FileSystemError.AlreadyExists"/>. The check and the creation are a single operation.</summary>
    Fail,

    /// <summary>Replaces its content.</summary>
    Overwrite,

    /// <summary>Leaves it as it is, and goes on as if it had been copied.</summary>
    Skip,

    /// <summary>
    /// Replaces its content if it was last changed before the source, and otherwise leaves it as it is. The times are compared
    /// before copying, so a change made right after that is not noticed.
    /// </summary>
    OverwriteOlder,
}
