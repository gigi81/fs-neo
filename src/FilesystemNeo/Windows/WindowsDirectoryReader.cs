using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FilesystemNeo.Native;

namespace FilesystemNeo.Windows;

[SupportedOSPlatform("windows")]
internal sealed unsafe class WindowsDirectoryReader : DirectoryReader
{
    private readonly WindowsFilesystem _fileSystem;
    private readonly string _path;
    private readonly FindHandle? _handle;
    private Kernel32.FindData _data;
    private bool _hasData;

    public WindowsDirectoryReader(WindowsFilesystem fileSystem, string path)
    {
        _fileSystem = fileSystem;
        _path = path;
        nint handle;
        fixed (Kernel32.FindData* data = &_data)
        {
            handle = Kernel32.FindFirstFile(
                WindowsPath.ToNative(WindowsPath.Combine(path, "*")),
                Kernel32.FindExInfoBasic,
                data,
                Kernel32.FindExSearchNameMatch,
                null,
                Kernel32.FIND_FIRST_EX_LARGE_FETCH);
        }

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
                throw BaseFilesystem.NotADirectory(path);
            default:
                throw fileSystem.NativeError(error, path);
        }
    }

    public override bool TryRead(out ListedEntry entry)
    {
        while (MoveNext())
        {
            string name;
            fixed (ushort* pointer = _data.Name)
            {
                name = new string((char*)pointer);
            }

            _hasData = false;
            if (name is "." or "..")
            {
                continue;
            }

            entry = new ListedEntry(
                name,
                WindowsFilesystem.GetKind(_data.Attributes, _data.ReparseTag),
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

        fixed (Kernel32.FindData* data = &_data)
        {
            _hasData = Kernel32.FindNextFile(_handle, data) != 0;
        }

        if (!_hasData && Marshal.GetLastPInvokeError() is var error and not Win32Error.NoMoreFiles)
        {
            throw _fileSystem.NativeError(error, _path);
        }

        return _hasData;
    }
}
