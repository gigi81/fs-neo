namespace FileSystemNeo.Tests;

public enum FileSystemKind
{
    Native,
    InMemory,

    /// <summary>An overlay on top of the native filesystem.</summary>
    Overlay,
}
