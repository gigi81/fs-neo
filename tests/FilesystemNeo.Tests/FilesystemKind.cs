namespace FilesystemNeo.Tests;

public enum FilesystemKind
{
    Native,
    InMemory,

    /// <summary>An overlay on top of the native filesystem.</summary>
    Overlay,
}
