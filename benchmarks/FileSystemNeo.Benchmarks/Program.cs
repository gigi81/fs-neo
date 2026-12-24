using BenchmarkDotNet.Running;

// Run with: dotnet run -c Release --project benchmarks/FileSystemNeo.Benchmarks -- --filter "*"
BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
