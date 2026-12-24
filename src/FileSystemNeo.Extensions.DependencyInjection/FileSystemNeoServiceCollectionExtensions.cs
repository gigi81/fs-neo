using FileSystemNeo;
using FileSystemNeo.Abstractions;
using Microsoft.Extensions.DependencyInjection.Extensions;

// In the namespace of the container, as is usual for these methods, so that they are found without another using.
namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers an <see cref="IFileSystem"/> with a service collection, as a singleton.</summary>
/// <remarks>
/// <see cref="AddNativeFileSystem"/> never replaces another registration, while the others always do. So whatever the order,
/// tests and dry runs can add theirs to the services of an application and be sure that the disk stays as it is.
/// </remarks>
public static class FileSystemNeoServiceCollectionExtensions
{
    /// <summary>Adds the filesystem of the OS, unless there is already an <see cref="IFileSystem"/>.</summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddNativeFileSystem(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IFileSystem>(static _ => NativeFileSystem.Current);
        return services;
    }

    /// <summary>Adds an empty filesystem in memory, in place of any other. Each container has its own.</summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddInMemoryFileSystem(this IServiceCollection services) =>
        Replace(services, static () => new InMemoryFileSystem());

    /// <summary>
    /// Adds a filesystem that reads from the disk but keeps all the changes in memory, in place of any other. Each container
    /// has its own.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddOverlayFileSystem(this IServiceCollection services) =>
        Replace(services, static () => new OverlayFileSystem());

    /// <summary>
    /// Adds a filesystem that reads from another but keeps all the changes in memory, in place of any other. Each container
    /// has its own.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="lower">The filesystem to read from, which never changes.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddOverlayFileSystem(this IServiceCollection services, BaseFileSystem lower)
    {
        ArgumentNullException.ThrowIfNull(lower);
        return Replace(services, () => new OverlayFileSystem(lower));
    }

    private static IServiceCollection Replace(IServiceCollection services, Func<IFileSystem> create)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.RemoveAll<IFileSystem>();
        return services.AddSingleton(_ => create());
    }
}
