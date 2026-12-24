using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Entries;

internal sealed class NeoTempFile(BaseFileSystem fileSystem, string path) : NeoFile(fileSystem, path), ITempFile
{
    public async ValueTask DisposeAsync()
    {
        try
        {
            await Delete().ConfigureAwait(false);
        }
        catch (FileSystemException)
        {
            // An exception here would hide the one that may have caused the disposal.
        }
    }
}
