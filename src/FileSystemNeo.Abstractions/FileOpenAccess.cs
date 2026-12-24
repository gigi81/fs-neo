namespace FileSystemNeo.Abstractions;

/// <summary>What can be done with an open file.</summary>
[Flags]
public enum FileOpenAccess
{
    /// <summary>Reading.</summary>
    Read = 1,

    /// <summary>Writing.</summary>
    Write = 2,

    /// <summary>Both.</summary>
    ReadWrite = Read | Write,
}
