# Performance

How FileSystemNeo compares with the filesystem API of .NET (`System.IO`). The benchmarks are in
`benchmarks/FileSystemNeo.Benchmarks`, and use [BenchmarkDotNet](https://benchmarkdotnet.org/).

## What is measured

| Class | What it does |
|---|---|
| `WholeFileComparison` | Reads and writes a whole file at once, of 4 KB and 1 MB |
| `StreamComparison` | Reads and writes 16 MB through a stream, in chunks of 4 KB and 128 KB |
| `RandomAccessComparison` | Reads and writes blocks of 4 KB at random offsets of an open file |
| `ListingComparison` | Lists 1,000 files: in one directory, in a tree, and with their metadata |
| `EntryComparison` | `Exists`, `GetInfo`, create and delete, move, and copy (1 MB) |

- **.NET, async** is the baseline where it exists, as it is the closest to what this library does.
- **.NET, sync** is the baseline of everything else: .NET has no asynchronous way to list, copy, move, delete or examine files.
  FileSystemNeo runs those on the thread pool, so that the caller is not blocked, and that trip is part of its times.
- No stream has a buffer: it is the default of this library, and .NET is asked for the same.

```bash
dotnet run -c Release --project benchmarks/FileSystemNeo.Benchmarks -- --filter "*"
```

Everything takes about six minutes. Use `--filter "*StreamComparison*"` to run one class. The files are created in the temporary
directory of the system: set `TMPDIR` (`TMP` on Windows) to measure another disk. The benchmarks run on .NET 10, whose runtime has
to be installed, because BenchmarkDotNet 0.15.8 cannot run on .NET 11.

## Results

BenchmarkDotNet 0.15.8, .NET 10.0.16, Intel Xeon 2.10 GHz, 4 cores, Linux (a virtual machine, ext4). Mean of 6 iterations after 2
warm-up iterations. Smaller is better. The ratio is to the baseline: .NET async if there is one, .NET sync otherwise.

### Content

| | .NET, async | .NET, sync | FileSystemNeo | Ratio | Allocated (.NET async / FileSystemNeo) |
|---|---:|---:|---:|---:|---:|
| Read a file, 4 KB | 5.5 µs | 2.5 µs | 8.2 µs | 1.50 | 4.4 / 4.9 KB |
| Read a file, 1 MB | 313 µs | 161 µs | 274 µs | 0.88 | 1,026 / 1,027 KB |
| Write a file, 4 KB | 176 µs | 136 µs | 171 µs | 0.97 | 0.4 / 0.9 KB |
| Write a file, 1 MB | 1,081 µs | 888 µs | 901 µs | 0.84 | 0.4 / 0.9 KB |
| Read a stream, 4 KB chunks | 3.1 ms | 1.4 ms | 3.7 ms | 1.17 | 0.6 / 1.0 KB |
| Read a stream, 128 KB chunks | 0.92 ms | 0.77 ms | 0.96 ms | 1.04 | 0.6 / 1.0 KB |
| Write a stream, 4 KB chunks | 23.7 ms | 21.7 ms | 26.2 ms | 1.11 | 0.6 / 1.0 KB |
| Write a stream, 128 KB chunks | 1.5 ms | 1.4 ms | 1.7 ms | 1.12 | 0.6 / 1.0 KB |
| Random read, per block | 0.77 µs | 0.32 µs | 0.82 µs | 1.06 | 0 / 0 B |
| Random write, per block | 5.9 µs | 5.0 µs | 5.9 µs | 0.99 | 0 / 0 B |

### Entries

| | .NET, sync | FileSystemNeo | Ratio | Allocated (.NET / FileSystemNeo) |
|---|---:|---:|---:|---:|
| List 1,000 files | 196 µs | 311 µs | 1.59 | 117 / 214 KB |
| List 1,000 files in a tree | 401 µs | 632 µs | 1.58 | 141 / 255 KB |
| List 1,000 files with metadata | 831 µs | 984 µs | 1.18 | 352 / 624 KB |
| Exists | 0.48 µs | 1.47 µs | 3.07 | 0 / 0 B |
| Get the metadata | 0.60 µs | 1.64 µs | 2.73 | 232 / 328 B |
| Create and delete | 5.3 µs | 15.9 µs | 3.00 | 160 / 615 B |
| Move | 3.3 µs | 4.2 µs | 1.30 | 0 / 257 B |
| Copy over a file, 1 MB | 1,030 µs | 1,025 µs | 0.99 | 128 / 1,024 B |

### Notes on the numbers

- They come from one virtual machine and a short job, and the files are in the cache of the system: they measure the cost of the
  calls, not the speed of the disk. Differences of 10 to 20 percent mean nothing, and the speed of the machine itself changes from
  day to day: only compare numbers of the same run.
- Only Linux was measured. Windows has asynchronous I/O of its own, and may be very different.
- Whole files of 1 MB, random access and copies take about the same time as with .NET.
- Small operations on entries take 1 to 11 µs longer than the synchronous calls of .NET. For `Exists` that is the trip to the
  thread pool: the call to the system by itself takes as long as `File.Exists`.
- The allocations of `Exists`, the metadata, create and delete, and move were measured again after they were reduced. Their times
  were not updated, as they did not change beyond the noise.

## What the measurements led to

- **Reads and writes reuse their objects.** Each one used to allocate about 180 bytes or more: 1.3 MB to read 16 MB in chunks of
  4 KB. Now an open file keeps the object of its last operation for the next one, as .NET does, so only operations that overlap
  allocate. What is left in the table is the cost of opening and closing the file.
- **Copies on Linux are made by the kernel** (`copy_file_range`), and only go through a buffer when it cannot. Run side by side, that
  is 5 to 10 percent faster for a cached file of 1 MB on ext4, which is within the noise. It should matter more on the filesystems
  that can share the content between files (Btrfs, XFS) or copy it on the server (NFS), but none of these was measured.
- **Calls that run on the thread pool reuse their objects** too. `Exists` used to allocate 136 bytes on Linux, and now nothing.
  On Windows about 200 are left, for a handle and for the path in the form that Windows needs. It is not faster in any way that matters: the gain is less work for the garbage collector.
- **There is no thread pool of our own.** A prototype with 16 threads took about twice as long for each `File.Exists`, one at a time
  (2.1 instead of 1.1 µs) and 16 at once (0.8 instead of 0.3 µs), because the result has to go back to the pool of .NET: otherwise
  the code of the caller would run on, and could block, the threads for I/O. It does win when the disk is slow: with 200 calls of
  100 ms, other work waited up to 100 ms for a thread of the shared pool, and not at all with separate threads. Programs that expect
  that, for example on network drives, can raise `ThreadPool.SetMinThreads`.
