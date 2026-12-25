using System.Runtime.CompilerServices;
using System.Text;

// These only work on the streams they are given.
using MemoryStream = System.IO.MemoryStream;
using StreamReader = System.IO.StreamReader;
using StreamWriter = System.IO.StreamWriter;

namespace FileSystemNeo.Abstractions;

/// <summary>Reads and writes whole files with a single call.</summary>
/// <remarks>
/// Text is read and written as UTF-8 unless another encoding is given, but the byte order mark of a file, if there is one,
/// always wins when reading. Without an explicit encoding, no byte order mark is written.
/// <para>
/// The methods that write are <b>not atomic</b>, except those that say so in their name. The others discard the old content first and
/// then write the new one: whoever reads the file in the meantime is refused or, if it is not a .NET program on Unix, sees a part of
/// it, and a failure, a cancellation or a crash leaves it incomplete.
/// </para>
/// </remarks>
public static class FileContentExtensions
{
    private const int BufferSize = 16 * 1024;

    private static readonly UTF8Encoding DefaultEncoding = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly FileOpenOptions CreateOptions = new() { Mode = FileOpenMode.Create, Access = FileOpenAccess.Write };

    private static readonly FileOpenOptions AppendOptions = new() { Mode = FileOpenMode.Append, Access = FileOpenAccess.Write };

    /// <summary>Reads the whole content of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public static async Task<byte[]> ReadAllBytes(this IFile file, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        var stream = await file.OpenRead(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var length = stream.CanSeek ? stream.Length : 0;
            if (length > Array.MaxLength)
            {
                throw new IOException($"The file is too big to be read at once: '{file.Path}'.");
            }

            if (length == 0)
            {
                // Some special files, like those in /proc, claim to be empty.
                using var content = new MemoryStream();
                await stream.CopyToAsync(content, cancellationToken).ConfigureAwait(false);
                return content.ToArray();
            }

            var buffer = new byte[length];
            var count = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken)
                .ConfigureAwait(false);
            return count == buffer.Length ? buffer : buffer[..count];
        }
    }

    /// <summary>Reads the whole content of a file as text.</summary>
    /// <param name="file">The file.</param>
    /// <param name="encoding">The encoding, or <see langword="null"/> for UTF-8.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public static async Task<string> ReadAllText(
        this IFile file, Encoding? encoding = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        using var reader = await OpenReader(file, encoding, cancellationToken).ConfigureAwait(false);
        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the lines of a file one at a time, without keeping the whole content in memory.</summary>
    /// <param name="file">The file. It stays open until the end of the enumeration.</param>
    /// <param name="encoding">The encoding, or <see langword="null"/> for UTF-8.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The lines, without the characters that end them.</returns>
    public static IAsyncEnumerable<string> ReadLines(
        this IFile file, Encoding? encoding = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        return ReadLinesCore(file, encoding, cancellationToken);
    }

    /// <summary>Writes a file, creating it or replacing its whole content.</summary>
    /// <param name="file">The file.</param>
    /// <param name="content">The new content.</param>
    /// <param name="cancellationToken">Cancels the operation. What was already written stays there.</param>
    public static Task WriteAllBytes(this IFile file, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        return WriteBytes(file, CreateOptions, content, cancellationToken);
    }

    /// <inheritdoc cref="WriteAllBytes"/>
    /// <param name="file">The file.</param>
    /// <param name="content">The new content.</param>
    /// <param name="encoding">The encoding, or <see langword="null"/> for UTF-8 without a byte order mark.</param>
    /// <param name="cancellationToken">Cancels the operation. What was already written stays there.</param>
    public static Task WriteAllText(
        this IFile file, string? content, Encoding? encoding = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        encoding ??= DefaultEncoding;
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(content ?? "")];
        return WriteBytes(file, CreateOptions, bytes, cancellationToken);
    }

    /// <inheritdoc cref="WriteAllBytes"/>
    /// <param name="file">The file.</param>
    /// <param name="lines">The lines. Each of them is followed by the line ending of the current OS.</param>
    /// <param name="encoding">The encoding, or <see langword="null"/> for UTF-8 without a byte order mark.</param>
    /// <param name="cancellationToken">Cancels the operation. What was already written stays there.</param>
    public static Task WriteAllLines(
        this IFile file, IEnumerable<string> lines, Encoding? encoding = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(lines);
        return WriteLines(file, CreateOptions, lines, encoding ?? DefaultEncoding, cancellationToken);
    }

    /// <summary>Writes at the end of a file, creating it if needed.</summary>
    /// <param name="file">The file.</param>
    /// <param name="content">What to add.</param>
    /// <param name="cancellationToken">Cancels the operation. What was already written stays there.</param>
    public static Task AppendAllBytes(this IFile file, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        return WriteBytes(file, AppendOptions, content, cancellationToken);
    }

    /// <inheritdoc cref="AppendAllBytes"/>
    /// <param name="file">The file.</param>
    /// <param name="content">What to add.</param>
    /// <param name="encoding">
    /// The encoding, or <see langword="null"/> for UTF-8. If it has a byte order mark, that is only written to an empty file.
    /// </param>
    /// <param name="cancellationToken">Cancels the operation. What was already written stays there.</param>
    public static async Task AppendAllText(
        this IFile file, string? content, Encoding? encoding = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        encoding ??= DefaultEncoding;
        var bytes = encoding.GetBytes(content ?? "");
        var stream = await file.Open(AppendOptions, cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var preamble = encoding.GetPreamble();
            if (preamble.Length > 0 && await file.Size(cancellationToken).ConfigureAwait(false) == 0)
            {
                bytes = [.. preamble, .. bytes];
            }

            await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc cref="AppendAllBytes"/>
    /// <param name="file">The file.</param>
    /// <param name="lines">The lines to add. Each of them is followed by the line ending of the current OS.</param>
    /// <param name="encoding">The encoding, or <see langword="null"/> for UTF-8.</param>
    /// <param name="cancellationToken">Cancels the operation. What was already written stays there.</param>
    public static Task AppendAllLines(
        this IFile file, IEnumerable<string> lines, Encoding? encoding = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var text = new StringBuilder();
        foreach (var line in lines)
        {
            text.Append(line).Append(Environment.NewLine);
        }

        return file.AppendAllText(text.ToString(), encoding, cancellationToken);
    }

    /// <summary>
    /// Creates a file or replaces an existing one, all at once: whatever happens, there is either the old content or the new one.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="content">The new content.</param>
    /// <param name="cancellationToken">Cancels the operation, which leaves the file as it was.</param>
    /// <remarks>
    /// <para>
    /// The content is written to a temporary file in the same directory, flushed to the disk, and then moved over the file. This is
    /// good for settings and state that must survive a crash, but much slower than
    /// <see cref="WriteAllBytes(IFile, ReadOnlyMemory{byte}, CancellationToken)"/>.
    /// </para>
    /// <para>
    /// The result is a new file: it keeps the permissions of the old one on Unix, but not its owner, attributes or creation time. If
    /// the file is a symbolic link, the link is replaced and its target does not change. When many do it at the same time, the last one
    /// wins. If the process is killed, the temporary file, whose name ends with <c>.tmp</c>, can be left behind.
    /// </para>
    /// </remarks>
    /// <exception cref="FileSystemException">
    /// <see cref="FileSystemError.NotFound"/>: the directory does not exist. <see cref="FileSystemError.IsADirectory"/>: there is a
    /// directory. <see cref="FileSystemError.InUse"/> or <see cref="FileSystemError.AccessDenied"/>: on Windows, also when somebody has the
    /// file open.
    /// </exception>
    public static async Task WriteAllBytesAtomic(
        this IFile file, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        UnixPermissions? permissions = null;
        try
        {
            permissions = (await file.GetInfo(cancellationToken).ConfigureAwait(false)).Permissions;
        }
        catch (FileSystemException e) when (e.Error == FileSystemError.NotFound)
        {
        }

        var temporary = file.Parent!.File($".{Guid.NewGuid():N}.tmp");
        var options = new FileOpenOptions
        {
            Mode = FileOpenMode.CreateNew,
            Access = FileOpenAccess.Write,
            Sharing = FileSharing.None,

            // Nobody must be able to read the new content if they could not read the old one.
            CreatePermissions = permissions is null ? null : UnixPermissions.UserRead | UnixPermissions.UserWrite,
        };
        try
        {
            var output = await temporary.OpenRandomAccess(options, cancellationToken).ConfigureAwait(false);
            await using (output.ConfigureAwait(false))
            {
                await output.Write(content, 0, cancellationToken).ConfigureAwait(false);
                if (permissions is { } value)
                {
                    await temporary.SetPermissions(value, cancellationToken).ConfigureAwait(false);
                }

                await output.Flush(cancellationToken).ConfigureAwait(false);
            }

            await temporary.MoveTo(file, new MoveOptions { Overwrite = true, AllowCopy = false }, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            try
            {
                await temporary.Delete(CancellationToken.None).ConfigureAwait(false);
            }
            catch (FileSystemException)
            {
                // What matters is the first error.
            }

            throw;
        }
    }

    /// <inheritdoc cref="WriteAllBytesAtomic"/>
    /// <param name="file">The file.</param>
    /// <param name="content">The new content.</param>
    /// <param name="encoding">The encoding, or <see langword="null"/> for UTF-8 without a byte order mark.</param>
    /// <param name="cancellationToken">Cancels the operation, which leaves the file as it was.</param>
    public static Task WriteAllTextAtomic(
        this IFile file, string? content, Encoding? encoding = null, CancellationToken cancellationToken = default)
    {
        encoding ??= DefaultEncoding;
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(content ?? "")];
        return file.WriteAllBytesAtomic(bytes, cancellationToken);
    }

    private static async Task<StreamReader> OpenReader(IFile file, Encoding? encoding, CancellationToken cancellationToken) =>
        new(
            await file.OpenRead(cancellationToken).ConfigureAwait(false),
            encoding ?? DefaultEncoding,
            detectEncodingFromByteOrderMarks: true,
            BufferSize);

    private static async IAsyncEnumerable<string> ReadLinesCore(
        IFile file, Encoding? encoding, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var reader = await OpenReader(file, encoding, cancellationToken).ConfigureAwait(false);
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            yield return line;
        }
    }

    private static async Task WriteBytes(
        IFile file, FileOpenOptions options, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var stream = await file.Open(options, cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task WriteLines(
        IFile file, FileOpenOptions options, IEnumerable<string> lines, Encoding encoding, CancellationToken cancellationToken)
    {
        var writer = new StreamWriter(await file.Open(options, cancellationToken).ConfigureAwait(false), encoding, BufferSize);
        await using (writer.ConfigureAwait(false))
        {
            foreach (var line in lines)
            {
                await writer.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
