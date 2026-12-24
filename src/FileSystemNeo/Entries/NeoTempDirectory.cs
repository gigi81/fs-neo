using FileSystemNeo.Abstractions;

namespace FileSystemNeo.Entries;

internal sealed class NeoTempDirectory(BaseFileSystem fileSystem, string path) : NeoDirectory(fileSystem, path), ITempDirectory
{
    public async ValueTask DisposeAsync()
    {
        try
        {
            await Delete(recursive: true).ConfigureAwait(false);
        }
        catch (FileSystemException)
        {
            // An exception here would hide the one that may have caused the disposal.
        }
    }
}
