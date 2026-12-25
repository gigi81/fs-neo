# FileSystemNeo

[![Build](https://github.com/gigi81/fs-neo/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/gigi81/fs-neo/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/github/license/gigi81/fs-neo)](https://github.com/gigi81/fs-neo/blob/main/LICENSE.md)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)

An async-first filesystem library for .NET. It calls the APIs of Windows, Linux and macOS directly instead of going through
`System.IO.File` and friends, and hides them behind interfaces, so that the same code can work on the disk, in memory, or on the
disk without ever changing it.

> **Status:** early development. The API may still change before 1.0.

## Getting started

```bash
dotnet add package FileSystemNeo --prerelease
```

| Package | For |
|---|---|
| `FileSystemNeo` | the filesystems. It brings the next one |
| `FileSystemNeo.Abstractions` | the interfaces, for libraries that leave the choice to who uses them |
| `FileSystemNeo.Extensions.DependencyInjection` | the registration with `Microsoft.Extensions.DependencyInjection` |

The packages are on NuGet from the first release on: if there is none yet, reference `src/FileSystemNeo/FileSystemNeo.csproj`.

```csharp
using FileSystemNeo;
using FileSystemNeo.Abstractions;

IFileSystem fileSystem = NativeFileSystem.Current;

// These are only references to a path: nothing is touched until a method is awaited.
IDirectory notes = fileSystem.DirectoryFromPath("notes");
IFile file = notes.File("2026/today.txt");

await file.Parent!.Create();
await file.WriteAllText("Hello");
Console.WriteLine(await file.ReadAllText());

await file.CopyTo(notes.File("copy.txt"), overwrite: true);
await file.WriteAllTextAtomic("Either this or the old text, even if the machine crashes");
Console.WriteLine((await file.GetInfo()).LastModified);
```

### Listing

```csharp
var options = new ListOptions { Pattern = "*.txt", Recursive = true };
await foreach (var (entry, info) in notes.GetEntriesWithInfo(options))
{
    Console.WriteLine($"{notes.GetRelativePath(entry)}: {info.Size} bytes");
}
```

### Copying and moving directories

```csharp
await notes.CopyTo(fileSystem.DirectoryFromPath("backup"), new DirectoryCopyOptions
{
    IfExists = ExistingFileAction.OverwriteOlder,
    Filter = entry => entry.Name != ".git",
    Progress = new Progress<CopyProgress>(p => Console.WriteLine($"{p.Fraction:P0} {p.Entry.Name}")),
    MeasureFirst = true, // Only needed for the percentage: it searches the whole directory before copying.
});

await notes.MoveTo(fileSystem.DirectoryFromPath("/mnt/other-disk/notes"));
```

### Streams and random access

```csharp
await using (Stream stream = await file.OpenAppend())
{
    await stream.WriteAsync("More"u8.ToArray());
}

// Can be used by many operations at the same time.
await using IRandomAccessFile random = await file.OpenRandomAccess();
var buffer = new byte[4];
int count = await random.Read(buffer, offset: 5);
```

`IFile.Open` takes a `FileOpenOptions` for everything else: modes, sharing, a buffer, reserving space, permissions of new files.

### Errors

Whatever the OS, a failure is a `FileSystemException` whose `Error` tells the reason.

```csharp
try
{
    await notes.File("missing.txt").ReadAllBytes();
}
catch (FileSystemException e) when (e.Error == FileSystemError.NotFound)
{
    Console.WriteLine($"Not there: {e.Path}");
}
```

## Filesystems

| | Reads from | Writes to | Good for |
|---|---|---|---|
| `NativeFileSystem.Current` | the disk | the disk | everyday use |
| `new InMemoryFileSystem()` | memory | memory | tests |
| `new OverlayFileSystem()` | the disk | memory | dry runs, and tests on real files |

An overlay can be put on top of any of these, another overlay included. Write your code against `IFileSystem`, `IDirectory` and
`IFile`, from the `FileSystemNeo.Abstractions` package, and it works on all of them.

### Dependency injection

With the `FileSystemNeo.Extensions.DependencyInjection` package, an application can take an `IFileSystem` from its container:

```csharp
services.AddNativeFileSystem();   // the disk
services.AddInMemoryFileSystem(); // or memory
services.AddOverlayFileSystem();  // or the disk, without changing it
```

`AddNativeFileSystem` leaves another filesystem in place, and the other two replace it. So the tests of an application can add
`AddInMemoryFileSystem` before or after its own services, and never touch the disk.

## How it behaves

**[docs/BEHAVIOR.md](https://github.com/gigi81/fs-neo/blob/main/docs/BEHAVIOR.md) describes every operation in detail:** which ones are
atomic, what is left after a failure, what is copied, and how the systems differ. Some things to know:

- **Copying over a file is not atomic**, and neither is `WriteAllText`: if they fail, the old content is lost. There are atomic versions of
  both.
- **Moving is atomic on the same volume.** To another one, the source is only deleted once the destination is complete and on the disk.
- **Asynchronous I/O:** on Windows, reads and writes use overlapped I/O and block no thread. Everything else, and all of it on Linux and
  macOS, runs on the thread pool, as those systems have no good alternative.
- **`ValueTask`s must be awaited only once**, as always. The objects behind them are used again.
- **Streams have no buffer** unless `FileOpenOptions.BufferSize` asks for one.
- **Locks are advisory on Linux and macOS:** .NET programs respect them, most others do not.
- **The creation time cannot be changed on Linux.**
- **The filesystems in memory store permissions but do not enforce them**, and the changes of an overlay cannot be written to the disk.

## Performance

Reading and writing takes about as long as with the asynchronous API of .NET, and most reads and writes allocate nothing. Small
operations, such as checking whether a file exists, take a few microseconds longer than the synchronous methods of .NET. The numbers,
how they were measured and their limits are in [docs/PERFORMANCE.md](https://github.com/gigi81/fs-neo/blob/main/docs/PERFORMANCE.md).

## Building

This takes the SDK of .NET 11; the library itself targets .NET 10.

```bash
dotnet build
dotnet test
dotnet run -c Release --project benchmarks/FileSystemNeo.Benchmarks -- --filter "*"
```

| Folder | Content |
|---|---|
| `src/FileSystemNeo.Abstractions` | the interfaces, and helpers that work on any implementation |
| `src/FileSystemNeo` | the implementations |
| `src/FileSystemNeo.Extensions.DependencyInjection` | the registration with `Microsoft.Extensions.DependencyInjection` |
| `tests/FileSystemNeo.Tests` | the tests, which run on Linux, Windows and macOS in CI |
| `tests/FileSystemNeo.Extensions.DependencyInjection.Tests` | the tests of the registration |
| `benchmarks/FileSystemNeo.Benchmarks` | the comparison with `System.IO` ([BenchmarkDotNet](https://benchmarkdotnet.org/)) |

## Releasing

Push a tag such as `v1.2.3`, or `v1.2.3-preview.1` for a prerelease, on a commit of `main` that passed CI:

```bash
git tag v1.2.3
git push origin v1.2.3
```

The `Publish` workflow tests, packs, tries the packages in a new program, publishes them to nuget.org and makes a GitHub release. The
version comes from the tag. nuget.org has to trust the workflow, which is set up once:

1. On nuget.org, add a [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) policy with the owner
   `gigi81`, the repository `fs-neo` and the workflow file `publish.yml`.
2. In the repository on GitHub, add the secret `NUGET_USER` with the name of the nuget.org profile. There is no API key.

## License

[MIT](https://github.com/gigi81/fs-neo/blob/main/LICENSE.md)
