using System.Runtime.CompilerServices;
using FileSystemNeo.Abstractions;
using FileSystemNeo.Unix;
using FileSystemNeo.Windows;

namespace FileSystemNeo.Tests;

/// <summary>Everything that only works on text or memory layouts, and so can be tested for all the platforms on any of them.</summary>
public class PathTests
{
    [Test]
    [Arguments("/", "/")]
    [Arguments("//a//b/", "/a/b")]
    [Arguments("/a/./b/../c", "/a/c")]
    [Arguments("/../..", "/")]
    [Arguments("a", "/current/a")]
    [Arguments("../a", "/a")]
    [Arguments(".", "/current")]
    [Arguments("/...", "/...")]
    [Arguments(@"/a\b", @"/a\b")]
    public void Unix_paths_are_resolved(string path, string expected) =>
        UnixPath.Resolve(path, () => "/current").Should().Be(expected);

    [Test]
    [Arguments("/", null, "/")]
    [Arguments("/a", "/", "a")]
    [Arguments("/a/b", "/a", "b")]
    public void Unix_paths_are_split(string path, string? parent, string name)
    {
        UnixPath.GetParent(path).Should().Be(parent);
        UnixPath.GetName(path).Should().Be(name);
        if (parent is not null)
        {
            UnixPath.Combine(parent, name).Should().Be(path);
        }
    }

    [Test]
    [Arguments(@"C:\", @"C:\")]
    [Arguments(@"C:", @"C:\")]
    [Arguments(@"C:\a\", @"C:\a")]
    [Arguments(@"C:\a\b", @"C:\a\b")]
    [Arguments(@"\\server\share", @"\\server\share\")]
    [Arguments(@"\\server\share\", @"\\server\share\")]
    [Arguments(@"\\server\share\a\", @"\\server\share\a")]
    public void Windows_paths_are_canonicalized(string path, string expected) =>
        WindowsPath.Canonicalize(path).Should().Be(expected);

    [Test]
    [Arguments(@"\\.\NUL")]
    [Arguments(@"\\.\C:\a")]
    [Arguments(@"\\?\C:\a")]
    [Arguments(@"\\server")]
    [Arguments(@"\\server\")]
    public void Windows_device_paths_are_rejected(string path) =>
        FluentActions.Invoking(() => WindowsPath.Canonicalize(path)).Should().Throw<ArgumentException>();

    [Test]
    [Arguments(@"C:\", null, @"C:\", @"\\?\C:\")]
    [Arguments(@"C:\a", @"C:\", "a", @"\\?\C:\a")]
    [Arguments(@"C:\a\b", @"C:\a", "b", @"\\?\C:\a\b")]
    [Arguments(@"\\server\share\", null, @"\\server\share\", @"\\?\UNC\server\share\")]
    [Arguments(@"\\server\share\a", @"\\server\share\", "a", @"\\?\UNC\server\share\a")]
    public void Windows_paths_are_split(string path, string? parent, string name, string native)
    {
        WindowsPath.GetParent(path).Should().Be(parent);
        WindowsPath.GetName(path).Should().Be(name);
        WindowsPath.ToNative(path).Should().Be(native);
        if (parent is not null)
        {
            WindowsPath.Combine(parent, name).Should().Be(path);
        }
    }

    [Test]
    [Arguments("a/b")]
    [Arguments(@"a\b")]
    [Arguments("a:b")]
    [Arguments("a?")]
    [Arguments("a\n")]
    [Arguments("a.")]
    [Arguments("a ")]
    [Arguments("..")]
    [Arguments("nul")]
    [Arguments("NUL.txt")]
    [Arguments("com1")]
    public void Invalid_Windows_names_are_rejected(string name) =>
        FluentActions.Invoking(() => WindowsPath.ValidateName(name)).Should().Throw<ArgumentException>();

    [Test]
    [Arguments("a.txt")]
    [Arguments(".gitignore")]
    [Arguments("null")]
    [Arguments("com10")]
    [Arguments("common")]
    public void Valid_Windows_names_are_accepted(string name) => WindowsPath.ValidateName(name);

    [Test]
    [Arguments("")]
    [Arguments(".")]
    [Arguments("..")]
    [Arguments("/a")]
    [Arguments("a/../../b")]
    [Arguments("a/./b")]
    [Arguments("a\0b")]
    public void Names_cannot_escape_the_directory(string name)
    {
        var root = NativeFileSystem.Current.Root;
        root.Invoking(r => r.File(name)).Should().Throw<ArgumentException>();
        root.Invoking(r => r.SubDirectory(name)).Should().Throw<ArgumentException>();
    }

    [Test]
    [Arguments("a/b", "/root/a/b")]
    [Arguments("a//b/", "/root/a/b")]
    public void Nested_paths_are_accepted(string path, string expected)
    {
        var root = new InMemoryFileSystem().DirectoryFromPath("/root");
        root.File(path).Path.Should().Be(expected);
        root.SubDirectory(path).Path.Should().Be(expected);
    }

    [Test]
    [Arguments("/a/b", "/a/b", ".")]
    [Arguments("/a/b", "/a/b/c/d", "c/d")]
    [Arguments("/a/b", "/a/c/d", "../c/d")]
    [Arguments("/a/b", "/", "../..")]
    [Arguments("/", "/a", "a")]
    [Arguments("/a/b", "/a/B/c", "../B/c")]
    public void Relative_paths_lead_to_the_entry(string from, string to, string expected)
    {
        var fileSystem = new InMemoryFileSystem();
        fileSystem.DirectoryFromPath(from).GetRelativePath(fileSystem.DirectoryFromPath(to)).Should().Be(expected);
    }

    [Test]
    [Arguments("a.tar.gz", "a.tar", ".gz")]
    [Arguments("a", "a", "")]
    [Arguments(".git", "", ".git")]
    [Arguments("a.", "a", "")]
    public void Extensions_are_the_same_as_in_dotnet(string name, string withoutExtension, string extension)
    {
        var file = new InMemoryFileSystem().Root.File(name);
        file.NameWithoutExtension.Should().Be(withoutExtension);
        file.Extension.Should().Be(extension);
    }

    [Test]
    [Arguments(@"C:\a\b", @"C:\", "a|b")]
    [Arguments(@"\\server\share\a", @"\\server\share\", "a")]
    [Arguments(@"..\a", null, "..|a")]
    [Arguments(@".\a/b", null, "a|b")]
    [Arguments(@"\a", "", "a")]
    [Arguments(@"\\?\C:\a", @"C:\", "a")]
    public void Windows_link_targets_are_understood(string target, string? root, string names)
    {
        var (actualRoot, actualNames) = WindowsPath.Split(target);
        actualRoot.Should().Be(root);
        string.Join('|', actualNames).Should().Be(names);
    }

    [Test]
    [Arguments(0xA000000C, @"C:\target", @"\??\C:\target", @"C:\target")]
    [Arguments(0xA000000C, @"..\target", @"..\target", @"..\target")]
    [Arguments(0xA0000003, "", @"\??\C:\target", @"C:\target")]
    [Arguments(0xA0000003, "", @"\??\UNC\server\share\a", @"\\server\share\a")]
    [Arguments(0xA0000003, "", @"\??\Volume{1}\", null)]
    [Arguments(0xA000001D, "", "", null)]
    public void Windows_reparse_points_are_parsed(uint tag, string displayName, string nativeName, string? expected)
    {
        var names = Encoding.Unicode.GetBytes(nativeName + displayName);
        byte[] data =
        [
            .. BitConverter.GetBytes(tag),
            0, 0, 0, 0,
            .. BitConverter.GetBytes((ushort)0),
            .. BitConverter.GetBytes((ushort)(nativeName.Length * 2)),
            .. BitConverter.GetBytes((ushort)(nativeName.Length * 2)),
            .. BitConverter.GetBytes((ushort)(displayName.Length * 2)),
            .. tag == 0xA000000C ? new byte[4] : [],
            .. names,
        ];
        ReparsePoint.GetTarget(data).Should().Be(expected);
    }

    [Test]
    public void Invalid_paths_are_rejected()
    {
        IFileSystem fileSystem = NativeFileSystem.Current;
        fileSystem.Invoking(f => f.FileFromPath("")).Should().Throw<ArgumentException>();
        fileSystem.Invoking(f => f.FileFromPath("a\0b")).Should().Throw<ArgumentException>();
        fileSystem.Invoking(f => f.FileFromPath("/")).Should().Throw<ArgumentException>();
    }

    [Test]
    public void Native_structures_have_the_documented_size()
    {
        Unsafe.SizeOf<Kernel32.FindData>().Should().Be(592);
        Unsafe.SizeOf<Kernel32.ByHandleFileInformation>().Should().Be(52);
        Unsafe.SizeOf<Kernel32.AttributeTagInfo>().Should().Be(8);
        Unsafe.SizeOf<Kernel32.FileBasicInfo>().Should().Be(40);
        Unsafe.SizeOf<Kernel32.FileIdInfo>().Should().Be(24);
        if (OperatingSystem.IsMacOS())
        {
            Unsafe.SizeOf<MacFileSystem.PreallocationRequest>().Should().Be(32);
            Unsafe.SizeOf<MacFileSystem.AttributeList>().Should().Be(24);
        }
    }
}
