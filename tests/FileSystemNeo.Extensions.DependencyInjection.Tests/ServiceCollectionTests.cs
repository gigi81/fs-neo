using FileSystemNeo.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace FileSystemNeo.Extensions.DependencyInjection.Tests;

public class ServiceCollectionTests
{
    [Test]
    public void The_native_filesystem_is_the_one_of_the_OS() =>
        Resolve(services => services.AddNativeFileSystem()).Should().BeSameAs(NativeFileSystem.Current);

    [Test]
    public void The_filesystem_is_a_singleton()
    {
        using var provider = new ServiceCollection().AddInMemoryFileSystem().BuildServiceProvider();
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<IFileSystem>().Should()
            .BeOfType<InMemoryFileSystem>()
            .And.BeSameAs(provider.GetRequiredService<IFileSystem>());
    }

    [Test]
    public void Each_container_has_its_own_filesystem_in_memory()
    {
        var services = new ServiceCollection().AddInMemoryFileSystem();
        using var first = services.BuildServiceProvider();
        using var second = services.BuildServiceProvider();
        first.GetRequiredService<IFileSystem>().Should().NotBeSameAs(second.GetRequiredService<IFileSystem>());
    }

    [Test]
    public void The_others_win_over_the_native_one_in_any_order()
    {
        Resolve(services => services.AddNativeFileSystem().AddInMemoryFileSystem()).Should().BeOfType<InMemoryFileSystem>();
        Resolve(services => services.AddInMemoryFileSystem().AddNativeFileSystem()).Should().BeOfType<InMemoryFileSystem>();
        Resolve(services => services.AddNativeFileSystem().AddOverlayFileSystem()).Should().BeOfType<OverlayFileSystem>();
        Resolve(services => services.AddOverlayFileSystem().AddNativeFileSystem()).Should().BeOfType<OverlayFileSystem>();
    }

    [Test]
    public void The_last_of_the_others_wins_and_is_the_only_one()
    {
        var services = new ServiceCollection().AddNativeFileSystem().AddInMemoryFileSystem().AddOverlayFileSystem();
        using var provider = services.BuildServiceProvider();
        provider.GetServices<IFileSystem>().Should().ContainSingle().Which.Should().BeOfType<OverlayFileSystem>();
    }

    [Test]
    public async Task An_overlay_does_not_change_the_disk()
    {
        await using var real = await NativeFileSystem.Current.CreateTempFile();
        await real.WriteAllText("before");
        var file = Resolve(services => services.AddOverlayFileSystem()).FileFromPath(real.Path);
        (await file.ReadAllText()).Should().Be("before");
        await file.WriteAllText("after");
        (await file.ReadAllText()).Should().Be("after");
        (await real.ReadAllText()).Should().Be("before");
    }

    [Test]
    public async Task An_overlay_can_be_on_top_of_any_filesystem()
    {
        var lower = new InMemoryFileSystem();
        await lower.FileFromPath("/file").WriteAllText("before");
        var file = Resolve(services => services.AddOverlayFileSystem(lower)).FileFromPath("/file");
        (await file.ReadAllText()).Should().Be("before");
        await file.Delete();
        (await lower.FileFromPath("/file").Exists()).Should().BeTrue();
    }

    [Test]
    public void Missing_arguments_are_refused()
    {
        IServiceCollection none = null!;
        FluentActions.Invoking(() => none.AddNativeFileSystem()).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => none.AddInMemoryFileSystem()).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => none.AddOverlayFileSystem()).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new ServiceCollection().AddOverlayFileSystem(null!)).Should().Throw<ArgumentNullException>();
    }

    private static IFileSystem Resolve(Action<IServiceCollection> add)
    {
        var services = new ServiceCollection();
        add(services);
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IFileSystem>();
    }
}
