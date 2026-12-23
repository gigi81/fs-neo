namespace FilesystemNeo.Abstractions;

public interface IDirectory
{
    IFile File(string name);

    IDirectory SubDirectory(string name);

    ValueTask<bool> Exists();

    ValueTask<long> Size();

    Task<IFile> GetFiles();
}
