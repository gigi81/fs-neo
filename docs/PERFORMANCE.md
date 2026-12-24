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
| Read a file, 4 KB | 9.9 µs | 3.3 µs | 20.9 µs | 2.11 | 4.4 / 5.1 KB |
| Read a file, 1 MB | 574 µs | 262 µs | 514 µs | 0.90 | 1,026 / 1,027 KB |
| Write a file, 4 KB | 505 µs | 385 µs | 478 µs | 0.95 | 0.4 / 1.1 KB |
| Write a file, 1 MB | 1,815 µs | 1,667 µs | 1,611 µs | 0.89 | 0.4 / 1.1 KB |
| Read a stream, 4 KB chunks | 6.4 ms | 2.2 ms | 9.7 ms | 1.51 | 0.6 / 1,313 KB |
| Read a stream, 128 KB chunks | 1.8 ms | 1.1 ms | 2.1 ms | 1.18 | 0.6 / 42 KB |
| Write a stream, 4 KB chunks | 34.3 ms | 27.2 ms | 39.2 ms | 1.14 | 0.6 / 1,249 KB |
| Write a stream, 128 KB chunks | 2.5 ms | 1.7 ms | 3.2 ms | 1.29 | 0.6 / 40 KB |
| Random read, per block | 1.25 µs | 0.51 µs | 1.27 µs | 1.02 | 0 / 184 B |
| Random write, per block | 9.6 µs | 7.2 µs | 9.1 µs | 0.94 | 0 / 176 B |

### Entries

| | .NET, sync | FileSystemNeo | Ratio | Allocated (.NET / FileSystemNeo) |
|---|---:|---:|---:|---:|
| List 1,000 files | 363 µs | 551 µs | 1.56 | 117 / 214 KB |
| List 1,000 files in a tree | 536 µs | 897 µs | 1.68 | 141 / 255 KB |
| List 1,000 files with metadata | 1,276 µs | 1,634 µs | 1.31 | 352 / 624 KB |
| Exists | 0.57 µs | 2.49 µs | 4.34 | 0 / 136 B |
| Get the metadata | 0.75 µs | 2.79 µs | 3.73 | 232 / 632 B |
| Create and delete | 6.5 µs | 32.8 µs | 5.04 | 160 / 767 B |
| Move | 4.1 µs | 11.8 µs | 2.89 | 0 / 339 B |
| Copy over a file, 1 MB | 1,757 µs | 1,646 µs | 0.94 | 128 / 1,008 B |

### Notes on the numbers

- They come from one virtual machine and a short job, and the files are in the cache of the system: they measure the cost of the
  calls, not the speed of the disk. The errors are wide, up to about half of the mean for .NET when listing, so differences of
  10 to 20 percent mean nothing.
- Only Linux was measured. Windows has asynchronous I/O of its own, and may be very different.
- Whole files of 1 MB, random access and copies take the same time as with .NET, within the noise.
- Small operations on entries take 2 to 26 µs longer than the synchronous calls of .NET. The trip to the thread pool is the
  obvious suspect, but how much of it that is was not measured.
- Every asynchronous read or write allocates about 180 bytes or more, for the task and the closure that take it to the thread pool.
  .NET allocates nothing, as it reuses the objects it needs. It adds up when reading or writing small chunks.
