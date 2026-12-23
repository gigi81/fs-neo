namespace FilesystemNeo.Abstractions;

public interface IFileSystem
{
    IDirectory Root { get; }

    IDirectory DirectoryFromPath(string path);

    IFile FileFromPath(string path);
}
