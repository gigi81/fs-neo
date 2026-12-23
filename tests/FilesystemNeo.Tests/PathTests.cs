using System.Runtime.CompilerServices;
using FilesystemNeo.Abstractions;
using FilesystemNeo.Unix;
using FilesystemNeo.Windows;

namespace FilesystemNeo.Tests;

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
    [Arguments("a/b")]
    [Arguments("a\0b")]
    public void Names_cannot_escape_the_directory(string name)
    {
        var root = NativeFilesystem.Current.Root;
        root.Invoking(r => r.File(name)).Should().Throw<ArgumentException>();
        root.Invoking(r => r.SubDirectory(name)).Should().Throw<ArgumentException>();
    }

    [Test]
    public void Invalid_paths_are_rejected()
    {
        IFileSystem fileSystem = NativeFilesystem.Current;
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
    }
}
