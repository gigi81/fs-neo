#pragma warning disable IDE0130 // The folder is only for tidiness, not part of the namespace.
// ReSharper disable once CheckNamespace
namespace FileSystemNeo.Abstractions;
#pragma warning restore IDE0130

/// <summary>Who can do what with a file or directory, as defined by Unix. The values are the usual octal ones.</summary>
[Flags]
public enum UnixPermissions
{
    /// <summary>Nobody can do anything.</summary>
    None = 0,

    /// <summary>Everybody else can execute the file, or go through the directory.</summary>
    OtherExecute = 0x001,

    /// <summary>Everybody else can write.</summary>
    OtherWrite = 0x002,

    /// <summary>Everybody else can read.</summary>
    OtherRead = 0x004,

    /// <summary>The group can execute the file, or go through the directory.</summary>
    GroupExecute = 0x008,

    /// <summary>The group can write.</summary>
    GroupWrite = 0x010,

    /// <summary>The group can read.</summary>
    GroupRead = 0x020,

    /// <summary>The owner can execute the file, or go through the directory.</summary>
    UserExecute = 0x040,

    /// <summary>The owner can write.</summary>
    UserWrite = 0x080,

    /// <summary>The owner can read.</summary>
    UserRead = 0x100,

    /// <summary>In a directory, only the owner of an entry can delete or rename it.</summary>
    Sticky = 0x200,

    /// <summary>The file is executed with the rights of its group, or the directory gives its group to new entries.</summary>
    SetGroup = 0x400,

    /// <summary>The file is executed with the rights of its owner.</summary>
    SetUser = 0x800,
}
