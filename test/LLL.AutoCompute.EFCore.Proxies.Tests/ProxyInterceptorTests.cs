using System.ComponentModel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Proxies;
using Microsoft.EntityFrameworkCore.Proxies.Internal;

namespace LLL.AutoCompute.EFCore.Proxies.Tests;

public class ProxyInterceptorTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();

        await using var context = new BlogContext(new DbContextOptionsBuilder<BlogContext>().UseSqlite(_connection).Options);
        await context.Database.EnsureCreatedAsync();
        context.Add(new Blog { Id = 1, Name = "blog", Posts = { new Post { Id = 1, Title = "first" }, new Post { Id = 2, Title = "second" } } });
        context.Add(new Tag { Id = 1, Label = "tag" });
        await context.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await _connection.DisposeAsync();

    private DbContextOptionsBuilder Builder() => new DbContextOptionsBuilder().UseSqlite(_connection);

    private static BlogContext Create(DbContextOptionsBuilder builder) => new(builder.Options);

    [Fact]
    public void InterceptorsRunInRegistrationOrder()
    {
        var log = Log.Start();
        using var context = Create(Builder().UseLazyLoadingProxies().AddProxyInterceptor<FirstInterceptor>().AddProxyInterceptor<SecondInterceptor>());

        var blog = context.Blogs.First();
        log.Clear();
        _ = blog.Name;

        log.Should().Equal("A:get_Name>", "B:get_Name>", "B:get_Name<", "A:get_Name<");
    }

    [Fact]
    public void AddingTheSameTypeTwice_IsIgnored()
    {
        var log = Log.Start();
        using var context = Create(Builder().UseLazyLoadingProxies().AddProxyInterceptor<FirstInterceptor>().AddProxyInterceptor<FirstInterceptor>());

        var blog = context.Blogs.First();
        log.Clear();
        _ = blog.Name;

        log.Should().Equal("A:get_Name>", "A:get_Name<");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WorksWhetherAddedBeforeOrAfterEnablingProxies(bool before)
    {
        var log = Log.Start();
        var builder = Builder();
        if (before)
            builder.AddProxyInterceptor<FirstInterceptor>().UseLazyLoadingProxies();
        else
            builder.UseLazyLoadingProxies().AddProxyInterceptor<FirstInterceptor>();
        using var context = Create(builder);

        var blog = context.Blogs.First();
        log.Clear();
        _ = blog.Name;

        log.Should().Equal("A:get_Name>", "A:get_Name<");
    }

    [Fact]
    public void RunsAfterEFCoreLazyLoading_SoTheNavigationIsAlreadyLoadedWhenItArrives()
    {
        var log = Log.Start();
        using var context = Create(Builder().UseLazyLoadingProxies().AddProxyInterceptor<LoadedProbeInterceptor>());

        var blog = context.Blogs.First();
        var posts = blog.Posts;

        log.Should().Contain("probe:loaded=True");
        posts.Should().HaveCount(2);
    }

    [Fact]
    public void RunsBeforeEFCoreChangeNotifications_ButTheyKeepWorking()
    {
        var log = Log.Start();
        using var context = Create(Builder().UseChangeTrackingProxies().AddProxyInterceptor<FirstInterceptor>());

        var blog = context.Blogs.First();
        ((INotifyPropertyChanged)blog).PropertyChanged += (_, e) => Log.Add($"PropertyChanged:{e.PropertyName}");
        log.Clear();

        blog.Name = "renamed";

        log.Should().Equal("A:set_Name>", "PropertyChanged:Name", "A:set_Name<");
    }

    [Fact]
    public void InterceptorReceivesTheContextAndEntityTypeOfTheProxy()
    {
        Log.Start();
        using var context = Create(Builder().UseLazyLoadingProxies().AddProxyInterceptor<FirstInterceptor>());

        var blog = context.Blogs.First();

        var interceptor = ((Castle.DynamicProxy.IProxyTargetAccessor)blog).GetInterceptors().OfType<FirstInterceptor>().Single();
        interceptor.Context.Should().BeSameAs(context);
        interceptor.EntityType.ClrType.Should().Be<Blog>();
    }

    [Fact]
    public void ConstructorMayTakeOnlyTheEntityType()
    {
        var log = Log.Start();
        using var context = Create(Builder().UseLazyLoadingProxies().AddProxyInterceptor<EntityTypeOnlyInterceptor>());

        var blog = context.Blogs.First();
        log.Clear();
        _ = blog.Name;

        log.Should().Equal("entityTypeOnly:Blog:get_Name");
    }

    [Fact]
    public void ProxiesCreatedByTheContext_AlsoGetTheInterceptors()
    {
        var log = Log.Start();
        using var context = Create(Builder().UseLazyLoadingProxies().AddProxyInterceptor<FirstInterceptor>());

        var blog = context.CreateProxy<Blog>();
        log.Clear();
        blog.Name = "created";

        log.Should().Equal("A:set_Name>", "A:set_Name<");
    }

    [Fact]
    public void RecordEntities_CanBeProxied()
    {
        Log.Start();
        using var context = Create(Builder().UseLazyLoadingProxies().AddProxyInterceptor<FirstInterceptor>());

        var tag = context.Tags.First();

        tag.Label.Should().Be("tag");
    }

    [Fact]
    public void ContextsWithDifferentInterceptors_ShareTheServiceProviderAndKeepTheirOwnInterceptors()
    {
        var log = Log.Start();
        using var first = Create(Builder().UseLazyLoadingProxies().AddProxyInterceptor<FirstInterceptor>());
        using var second = Create(Builder().UseLazyLoadingProxies().AddProxyInterceptor<SecondInterceptor>());

        // A singleton of EF Core's internal service provider: the same instance means the provider is shared
        first.GetService<IProxyFactory>().Should().BeSameAs(second.GetService<IProxyFactory>());

        var firstBlog = first.Blogs.First();
        var secondBlog = second.Blogs.First();
        log.Clear();
        _ = firstBlog.Name;
        _ = secondBlog.Name;

        log.Should().Equal("A:get_Name>", "A:get_Name<", "B:get_Name>", "B:get_Name<");
    }

    [Fact]
    public void WithoutEntityProxies_FailsClearly()
    {
        var build = () => Create(Builder().AddProxyInterceptor<FirstInterceptor>()).Blogs.ToList();

        build.Should().Throw<InvalidOperationException>().WithMessage("*UseLazyLoadingProxies*UseChangeTrackingProxies*");
    }

    [Fact]
    public void ProxiesTurnedOff_FailClearly()
    {
        // UseLazyLoadingProxies(false) adds the EF Core extension, but creates no proxies
        var build = () => Create(Builder().UseLazyLoadingProxies(false).AddProxyInterceptor<FirstInterceptor>()).Blogs.ToList();

        build.Should().Throw<InvalidOperationException>().WithMessage("*at least one of UseLazyLoadingProxies() or UseChangeTrackingProxies()*");
    }

    [Fact]
    public void InterceptorWithoutASupportedConstructor_FailsClearly()
    {
        var build = () => Create(Builder().UseLazyLoadingProxies().AddProxyInterceptor<WrongConstructorInterceptor>()).Blogs.ToList();

        build.Should().Throw<InvalidOperationException>().WithMessage("*WrongConstructorInterceptor*DbContext*IEntityType*");
    }

    [Fact]
    public void TypeThatIsNotAnInterceptor_FailsClearly()
    {
        var build = () => Create(Builder().UseLazyLoadingProxies().AddProxyInterceptor(typeof(string))).Blogs.ToList();

        build.Should().Throw<InvalidOperationException>().WithMessage("*String*IInterceptor*");
    }
}
