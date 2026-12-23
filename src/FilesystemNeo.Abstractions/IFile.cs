namespace FilesystemNeo.Abstractions;

public interface IFile
{
    Task<Stream> OpenRead();

    Task<Stream> OpenWrite();

    Task<Stream> OpenAppend();

    Task Create();

    Task Delete();

    ValueTask<bool> Exists();

    ValueTask<long> Size();
}
