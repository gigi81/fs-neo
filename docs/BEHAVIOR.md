# What each operation does

What you can count on, what you cannot, and what is left when something goes wrong. The library often does the same as `System.IO`,
but this page is the reference, not .NET.

- [In short](#in-short)
- [Rules for everything](#rules-for-everything)
- [Copying a file](#copying-a-file)
- [Moving a file](#moving-a-file)
- [Copying a directory](#copying-a-directory)
- [Moving a directory](#moving-a-directory)
- [Writing](#writing)
- [Creating and deleting](#creating-and-deleting)
- [Reading and listing](#reading-and-listing)
- [Metadata and links](#metadata-and-links)
- [Locks](#locks)
- [Power failures](#power-failures)
- [Errors](#errors)
- [Filesystems in memory](#filesystems-in-memory)
- [What differs from .NET](#what-differs-from-net)

## In short

*Atomic* means that others see the state before or the one after, never something in between, and that a failure leaves the state before.

| Operation | Atomic? | If it fails or is cancelled | If the destination exists |
|---|---|---|---|
| `file.CopyTo` | no | a new file is deleted, **an existing one is lost** | fails, or as `overwrite` / `IfExists` say |
| `file.CopyTo` with `Atomic` | yes | nothing changes | the same |
| `file.MoveTo`, same volume | yes | nothing changes | fails, or is replaced |
| `file.MoveTo`, other volume | the destination appears at once; the source is deleted later | nothing changes, or the file is in both places | fails, or is replaced |
| `directory.CopyTo` | no | what was copied stays | must be empty, or as `IfExists` says |
| `directory.MoveTo`, same volume | yes | nothing changes | fails |
| `directory.MoveTo`, other volume | the destination appears at once; the source is deleted later | nothing changes, or a part is in both places | fails |
| `WriteAllText`, `WriteAllBytes`, `WriteAllLines` | no | the file is incomplete, **the old content is lost** | is replaced |
| `WriteAllTextAtomic`, `WriteAllBytesAtomic` | yes | nothing changes | is replaced |
| `AppendAllText` and the like | no | a part may have been added | is extended |
| `file.Create(overwrite: false)`, `FileOpenMode.CreateNew` | yes | nothing changes | fails: only one caller wins |
| `file.Create()` | yes | nothing changes | loses its content |
| `file.Delete` | yes | nothing changes | |
| `directory.Create` | no | some of the parents may exist | does nothing |
| `directory.Delete()` | yes | nothing changes | |
| `directory.Delete(recursive: true)`, `DeleteContent` | no | a part is gone | |

A process that is killed, unlike an operation that fails, cannot clean up. The atomic operations then leave a temporary file or directory
next to the destination, with a name like `.0f8fad5bd9cb469fa165708e7b0e0a1c.tmp`. It is safe to delete.

## Rules for everything

- **References:** an `IFile` or `IDirectory` is only a path. It does not notice when something is moved or deleted.
- **Check and act:** between `Exists` and what you do next, anybody can change anything. Do it, and handle the failure.
- **Cancellation:** most operations are one call of the OS, which can only be cancelled before it starts. Copies stop between two pieces
  (up to 16 MB on Linux, 256 KB on macOS; Windows decides by itself). Recursive operations stop between two entries. Listing stops at the
  next entry. Nothing that was completed is undone.
- **Threads:** everything can be used by many threads at the same time, except streams, which do one thing at a time.
  `IRandomAccessFile` can read and write many times in parallel.
- **Arguments** are checked at once. An `ArgumentException` means that the filesystem was not touched.
- **Paths:** `.` and `..` are resolved on the text, without looking at links.

## Copying a file

`file.CopyTo(destination)` creates `destination`, whose directory must exist.

**While it runs** others can see an incomplete file. With `overwrite: true`, the old content is discarded first and the new one is written
in its place, so there is a time when neither is there. **If the copy fails then, the old content is lost**: on Linux and macOS the file is
incomplete, on Windows it is gone. When that matters:

```csharp
await file.CopyTo(destination, new FileCopyOptions { IfExists = ExistingFileAction.Overwrite, Atomic = true });
```

This copies to a temporary file in the same directory, writes it to the disk, and renames it over the destination. The price is the space for
both files, the time to flush the disk, and that the result is a *new* file: other hard links keep the old content, and if the destination was
a symbolic link, the link itself is replaced.

`IfExists` says what to do with an existing file:

| | |
|---|---|
| `Fail` | the default. Checked while creating the file, so nobody can slip in |
| `Overwrite` | writes over it |
| `Skip` | leaves it alone, and succeeds. Also checked while creating |
| `OverwriteOlder` | writes over it if its last change is older than the one of the source. Compared once, before copying |

**What is copied**

| | Linux and macOS | Windows | Another `IFileSystem` |
|---|---|---|---|
| Content | yes | yes | yes |
| Time of last change | yes | yes | yes |
| Time of last access | yes | the OS decides | yes |
| Time of creation | no | no | no |
| Permissions | yes, except set-user, set-group and sticky | not applicable | no |
| Attributes | hidden files start with a dot | yes | no |
| Owner and group | no: they are yours | no | no |
| Access control lists | no | no: inherited from the directory | no |
| Extended attributes, alternate streams | no | yes | no |

- If the source is a link, its target is copied.
- Copying a file to itself fails with `InUse`, whatever path or hard link leads to it.
- On Linux, filesystems such as Btrfs and XFS can share the content between the two files, so that the copy takes no time and no space. On
  Windows the same happens where the OS does it.
- If a program that is not in .NET writes to the source meanwhile, on Linux and macOS the copy can be a mix of old and new.

**Progress** goes to any `IProgress<CopyProgress>`:

```csharp
var progress = new Progress<CopyProgress>(p => Console.WriteLine($"{p.Fraction:P0} {p.Entry.Name}"));
await file.CopyTo(destination, new FileCopyOptions { Progress = progress });
```

`Progress<T>` calls you later and on another thread, and possibly out of order. Your own implementation is called by the copy itself: it must be
quick, and an exception stops the copy.

## Moving a file

**On the same volume** `file.MoveTo(destination)` renames the file. It takes no time whatever the size, it is atomic, and nothing about the file
changes. With `overwrite: true` an existing file is replaced in the same instant.

**On another volume, or another `IFileSystem`,** renaming is not possible. The steps are:

1. copy to a temporary file next to the destination,
2. flush it to the disk,
3. rename it to the destination, replacing an existing file if asked,
4. delete the source.

| If it fails | The source | The destination |
|---|---|---|
| in 1 to 3, or it is cancelled | is untouched | is as before |
| in 4 | is still there | is the complete new file |

So the content is never lost, and nobody ever sees a part of it. But it takes time and space, what others write to the source meanwhile can be
lost, and only [what is copied](#copying-a-file) is kept: the file changes owner if it was not yours.

If you need all or nothing, do not allow it. Then a different volume is an error, `DifferentVolume`:

```csharp
await file.MoveTo(destination, new MoveOptions { AllowCopy = false });
```

- Without `overwrite`, a file that appears at the destination at the last moment is not replaced. The OS guarantees that. A few filesystems of
  Linux and macOS cannot, so there an empty file is created first to take the name, and others can see it for an instant.
- Moving a file to itself does nothing, but fails if it does not exist. Moving it over another hard link to the same file removes the first name.
- Only the case of the name can change, also where the case does not matter.
- A symbolic link is moved as it is. If its target is a relative path, it may lead elsewhere from the new place.
- On Linux and macOS, those who have the file open do not notice. On Windows, that makes the move fail.
- Special files, such as pipes, cannot be moved to another volume.
- Two paths can be on different volumes even on the same disk: bind mounts and Btrfs subvolumes, for example.

## Copying a directory

`directory.CopyTo(destination)` copies everything inside, at any depth. `destination` is the copy itself, not the directory that contains it, and it is
created along with its missing parents.

```csharp
await source.CopyTo(backup, new DirectoryCopyOptions
{
    IfExists = ExistingFileAction.OverwriteOlder,
    Filter = entry => entry.Name != ".git",
    OnError = (entry, error) => { log.Add($"{entry.Path}: {error.Message}"); return true; },
    Progress = progress,
});
```

**It is not atomic.** Files are copied one at a time, each as with `file.CopyTo`. At the first error it stops, and what was already copied stays there.
The same happens if it is cancelled. Running it again with `ExistingFileAction.Skip` continues from there.

To make the copy appear all at once:

```csharp
var temporary = target.Parent!.SubDirectory("backup.tmp");
await source.CopyTo(temporary);
await temporary.MoveTo(target, new MoveOptions { AllowCopy = false });
```

| Situation | What happens |
|---|---|
| The destination exists and is empty | it is used |
| It is not empty, `IfExists` is `Fail` | `AlreadyExists`, before copying anything |
| It is not empty, any other `IfExists` | the two are merged. What is only at the destination stays |
| A file is where a directory should go, or the opposite | an error. Neither is ever replaced by the other |
| The destination is inside the source | `InsideItself`, before copying anything, even if a link hides it |
| A link in the source | see `Links` below |
| A link inside the destination | a file replaces it, rather than its target. Where a directory should go, it is an error |
| A pipe, a socket or a device in the source | `NotSupported`: reading it could wait forever |
| Something is deleted from the source meanwhile | an error if its name had been read already, otherwise it is not copied |

`Links` decides about the symbolic links inside the source. If the source itself is a link, it is always followed.

| | |
|---|---|
| `Copy` | the default: an identical link. Relative ones that lead inside the directory work in the copy, those that lead outside may not. Windows needs the [rights to create links](#metadata-and-links) |
| `Follow` | the target is copied instead. A link that leads nowhere, or back to a directory that contains it, is an error |
| `Skip` | links are left out |

`OnError` is asked about each entry that cannot be copied. Return `true` to go on without it. For a directory that cannot be read, that means without
all it contains.

New directories get the time of the last change and, on the same filesystem, the permissions and attributes. While they are being filled only their owner may
have more access than in the original. The directories that already existed keep their own.

`Progress` tells the bytes and files copied so far, and what is skipped counts as done. The totals and `Fraction` are `null`, because knowing them
means searching the whole source before copying anything, which takes a while with many files. Set `MeasureFirst = true` if you want them. `Filter` is then
called twice for each entry. The totals of a single file are always known, as it only takes to look at its size.

## Moving a directory

**On the same volume** `directory.MoveTo(destination)` renames the directory: it is atomic and takes no time, whatever is inside.

**On another volume, or another `IFileSystem`,** everything is copied to a temporary directory next to the destination and flushed, file by file, which is slow
with many small ones. Then that is renamed, and at last the source is deleted. The destination appears complete, all at once.

| If it fails | The source | The destination |
|---|---|---|
| while copying, or it is cancelled | is untouched | is not there |
| while deleting the source | a part is still there | is complete |

The second case is typically a file that is open on Windows, or a directory that you are not allowed to change. `MoveOptions.AllowCopy` works as for files, and `MeasureFirst` as for [copying](#copying-a-directory). A rename never
measures nor reports anything.

- The destination must not exist, not even as an empty directory, and its parent must. A directory is never replaced nor merged: use `CopyTo` for that.
- Moving it to itself does nothing, but fails if it does not exist. Moving it inside itself is `InsideItself`.
- On Windows, any file or directory open inside makes it fail.
- On the few filesystems of Linux and macOS that cannot rename without replacing, an *empty* directory created at the destination at the last moment is replaced.

## Writing

`WriteAllText`, `WriteAllBytes` and `WriteAllLines` open the file, discard its content and write the new one. A crash in between leaves an empty or
incomplete file. For settings, state, and anything that must survive:

```csharp
await settings.WriteAllTextAtomic(json);
```

This writes a temporary file, flushes it, and renames it over the old one. Whatever happens there is either the old content or the new one, and nobody sees
anything else. The new file keeps the permissions of the old one, but not its owner, attributes, creation time or access control list. It is much slower.

**Streams** are not buffered, unless `FileOpenOptions.BufferSize` asks for it: every write is a call of the OS. After `WriteAsync` completes, everybody sees
the content, also if your process is killed. With a buffer, that is only true after flushing or disposing.

- `OpenWrite` keeps what was there: write less, and the rest of the old content remains at the end.
- `OpenAppend` writes at the end that the file has at that moment, even if others are adding to it. Not on network filesystems.
- Big writes are not atomic: whoever reads at the same time can see a part of one.
- `PreallocationSize` makes a lack of space appear at the beginning, where the filesystem supports it.

## Creating and deleting

- `file.Create()` discards the content of an existing file. `Create(overwrite: false)` fails instead, and works as a lock between processes: only one succeeds.
- `directory.Create()` creates the missing parents too, and is happy if it exists. It does not tell whether it did.
- `file.Delete()` and `directory.Delete()` do nothing if the entry is not there, but fail with `NotFound` if the directory that should contain it is not there.
- On Linux and macOS a symbolic link that leads nowhere counts as a file: `directory.Delete()` fails with `NotFound`, and `file.Delete()` deletes it.
- `directory.Delete(recursive: true)` goes on until the first error, and does not restore what is gone. Links are deleted, never followed. On Linux and macOS
  not even somebody who replaces directories with links while it runs can trick it into leaving the directory. On Windows there is no such protection.
- `directory.DeleteContent()` does the same but keeps the directory, with its permissions.
- On Linux and macOS a file can be deleted while it is open: it goes on working for those who have it. On Windows that is `InUse`.
- On Windows files with the attribute `ReadOnly` cannot be deleted: `AccessDenied`. On Linux and macOS what counts is the permission to write in the directory.
- Nothing goes to a recycle bin.
- Temporary files and directories are deleted when disposed. That never throws, so it can fail without you knowing. If the process is killed, they stay.

## Reading and listing

- `Exists` is `false` also when it is not possible to know, for lack of permissions. A file is not a directory: `directory.Exists()` is `false` for a file.
- Listing is not a snapshot. It reads up to 128 entries at a time, so what others do meanwhile may or may not be seen, and an entry can be gone when you get to it.
- The order is the one of the filesystem, which can be any. Sort if it matters.
- Everything that is not a directory is listed as a file: links that lead nowhere, pipes and devices too.
- Recursive listings enter the links to directories, unless `ListOptions.FollowLinks` is off, but never go around in circles.
- Recursive listings stop at the first directory that cannot be read, unless `ListOptions.IgnoreInaccessible` is set.
- `directory.Size()` adds up the files without following links. Files with many hard links count many times.
- On Linux, names that are not valid UTF-8 are listed with replacement characters, and what they refer to cannot be opened.

## Metadata and links

- Times are rounded to what the filesystem stores: 2 seconds on FAT, for example. The time of creation cannot be changed on Linux.
- `SetPermissions` does not exist on Windows: `NotSupported`. On Linux and macOS it is not affected by the umask, which only restricts new entries.
- `SetAttributes` with something that does not exist on the current system fails before changing anything.
- `CreateSymbolicLink` stores the target as you write it. On Windows it needs administrator rights or the developer mode, and `/` becomes `\`.
- Reading, writing, copying and metadata follow links. Deleting, moving and `GetLinkTarget` do not.

## Locks

A file is locked as long as a stream or `IRandomAccessFile` is open. `FileSharing` says what others may do. The shortcuts allow:

| Open with | Others can use |
|---|---|
| `OpenRead` | `OpenRead`; on Linux and macOS, `OpenAppend` too |
| `OpenAppend` | nothing on Windows; on Linux and macOS, `OpenRead` and `OpenAppend` |
| `OpenWrite`, `OpenReadWrite` | nothing |

To append from many places on Windows, or to read a log while it is being written, everybody must agree:
`new FileOpenOptions { Mode = FileOpenMode.Append, Access = FileOpenAccess.Write, Sharing = FileSharing.ReadWrite }`.

- **On Windows** the OS enforces them on all programs.
- **On Linux and macOS** they are *advisory*, made with `flock`. This library and .NET respect them, most other programs do not. They do not prevent deleting,
  moving or replacing a file, and on network filesystems they may not work.
- Nothing waits for a lock: what is not possible fails with `InUse`.

## Power failures

The OS keeps what is written in memory, and writes it to the disk seconds later. If your *process* dies, nothing is lost. If the *machine* does, the last writes can
be, even of files that were closed. These wait for the disk:

- `IRandomAccessFile.Flush`,
- `WriteAllTextAtomic` and `WriteAllBytesAtomic`,
- `file.CopyTo` with `Atomic`,
- moving to another volume, before deleting the source.

After a power failure, the two atomic writes can show the old content rather than the new, as the new *name* may not have been written, but never a broken file. Flushing
a stream does not wait for the disk. All of this depends on disks and filesystems that tell the truth, which some do not. It was not tested by cutting the power.

## Errors

Whatever the OS, a failure is a `FileSystemException` with a `FileSystemError`, the path, and the native error code.

| Error | Typical reason |
|---|---|
| `NotFound` | the entry or a directory on the way to it is not there |
| `AlreadyExists` | something is at the destination |
| `AccessDenied` | permissions. On Windows also `ReadOnly` files, and some files in use |
| `InUse` | a lock, or the source and the destination are the same file |
| `IsADirectory`, `NotADirectory` | the entry is of the other type |
| `DirectoryNotEmpty` | deleting without `recursive`, or others adding files meanwhile |
| `InsideItself` | copying or moving a directory into itself |
| `DifferentVolume` | a move that would have to copy, and is not allowed to |
| `NoSpace` | the disk is full, or the quota is exhausted |
| `ReadOnly` | the volume is read-only |
| `InvalidPath` | a name that is too long or not valid, or too many links |
| `NotSupported` | the filesystem is not able to do it |
| `Unknown` | anything else: see `NativeErrorCode` |

It derives from `IOException`, and it is the only one for the state of the filesystem. The others are for mistakes in the program: `ArgumentException`,
`InvalidOperationException` (such as deleting a root), `NotSupportedException` (such as writing to a stream opened for reading), `ObjectDisposedException`.

## Filesystems in memory

`InMemoryFileSystem` and `OverlayFileSystem` follow the same rules, with these differences:

- every operation on names is atomic, copying files included. Recursive deletion too;
- permissions are stored but not enforced, and there are no volumes;
- locks work between the users of the same instance, and flushing does nothing;
- an overlay reads the disk when needed. If a file below it changes, it can show either version.

## What differs from .NET

| | `System.IO` | Here |
|---|---|---|
| Copying a directory | not available | `CopyTo` |
| Moving a directory to another volume | fails | copies and deletes, unless `AllowCopy` is off |
| Moving a file to another volume | on Linux and macOS, copies directly to the destination: a failure can lose the file being replaced | through a temporary file |
| Writing atomically | by hand | `WriteAllTextAtomic`, `FileCopyOptions.Atomic` |
| Deleting a missing directory | fails, while a missing file is fine | is fine for both |
| Moving a directory to itself | fails, while a file does nothing | does nothing for both |
| Errors | an exception type for each, different between systems | `FileSystemException.Error` |
