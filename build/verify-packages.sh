#!/usr/bin/env bash
# Installs the packages of a folder in a new program, and runs it: verify-packages.sh <folder> [version]
# Without a version, the one of the packages in the folder is used.
set -euo pipefail

packages=$(cd "$1" && pwd)
version=${2:-$(basename "$packages"/FileSystemNeo.Abstractions.*.nupkg .nupkg | sed 's/^FileSystemNeo\.Abstractions\.//')}
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
export NUGET_PACKAGES="$work/cache" # so that no other build of the same version is found

cat > "$work/nuget.config" <<XML
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$packages" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="FileSystemNeo*" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
XML

# The packages are for .NET 10, but only the SDK that builds them needs to be installed.
cat > "$work/Verify.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <RollForward>Major</RollForward>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="FileSystemNeo.Extensions.DependencyInjection" Version="[$version]" />
    <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="10.0.15" />
  </ItemGroup>
</Project>
XML

cat > "$work/Program.cs" <<'CS'
using FileSystemNeo.Abstractions;
using Microsoft.Extensions.DependencyInjection;

await Verify(new ServiceCollection().AddNativeFileSystem());
await Verify(new ServiceCollection().AddOverlayFileSystem());
await Verify(new ServiceCollection().AddInMemoryFileSystem());

static async Task Verify(IServiceCollection services)
{
    await using var provider = services.BuildServiceProvider();
    var fileSystem = provider.GetRequiredService<IFileSystem>();
    await using var directory = await fileSystem.CreateTempDirectory();
    var file = directory.File("file.txt");
    await file.WriteAllText("content");
    if (await file.ReadAllText() != "content")
    {
        throw new InvalidOperationException("The content is not what was written.");
    }

    Console.WriteLine($"{fileSystem.GetType().Name} works");
}
CS

cd "$work"
dotnet run -c Release
echo "The packages of version $version work"
