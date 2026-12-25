using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FileSystemNeo.Native;

namespace FileSystemNeo.Windows;

[SupportedOSPlatform("windows")]
internal sealed class WindowsDirectoryReader : DirectoryReader
{
    private readonly WindowsFileSystem _fileSystem;
    private readonly string _path;
    private readonly FindHandle? _handle;
    private Kernel32.FindData _data;
    private bool _hasData;

    public WindowsDirectoryReader(WindowsFileSystem fileSystem, string path)
    {
        _fileSystem = fileSystem;
        _path = path;
        var handle = Kernel32.FindFirstFile(
            WindowsPath.ToNative(WindowsPath.Combine(path, "*")),
            Kernel32.FindExInfoBasic,
            ref _data,
            Kernel32.FindExSearchNameMatch,
            0,
            Kernel32.FIND_FIRST_EX_LARGE_FETCH);
        if (handle != -1)
        {
            _handle = new FindHandle(handle);
            _hasData = true;
            return;
        }

        var error = Marshal.GetLastPInvokeError();
        switch (fileSystem.Stat(path, followLinks: true)?.Kind)
        {
            case EntryKind.Directory when error == Win32Error.FileNotFound:
                break; // An empty root: any other directory contains at least "." and "..".
            case EntryKind.File:
                throw BaseFileSystem.NotADirectory(path);
            default:
                throw fileSystem.NativeError(error, path);
        }
    }

    public override bool TryRead(out ListedEntry entry)
    {
        while (MoveNext())
        {
            var characters = MemoryMarshal.Cast<ushort, char>(_data.Name);
            var name = new string(characters[..characters.IndexOf('\0')]);
            _hasData = false;
            if (name is "." or "..")
            {
                continue;
            }

            entry = new ListedEntry(
                name,
                WindowsFileSystem.GetKind(_data.Attributes, _data.ReparseTag),
                (long)(((ulong)_data.SizeHigh << 32) | _data.SizeLow));
            return true;
        }

        entry = default;
        return false;
    }

    public override void Dispose() => _handle?.Dispose();

    private bool MoveNext()
    {
        if (_hasData)
        {
            return true;
        }

        if (_handle is null)
        {
            return false;
        }

        _hasData = Kernel32.FindNextFile(_handle, ref _data) != 0;
        if (!_hasData && Marshal.GetLastPInvokeError() is var error and not Win32Error.NoMoreFiles)
        {
            throw _fileSystem.NativeError(error, _path);
        }

        return _hasData;
    }
}
