using AwesomeAssertions;
using LLL.AutoCompute.EFCore.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace LLL.AutoCompute.EFCore.Tests.Options;

public class ConfigureAnalyzerTests
{
    private sealed class ContextA(DbContextOptions<ContextA> options) : DbContext(options);

    private sealed class ContextB(DbContextOptions<ContextB> options) : DbContext(options);

    // The model is cached per context type, so each test that observes the configuration has its own type.
    private sealed class ContextC(DbContextOptions<ContextC> options) : DbContext(options);

    private sealed class ContextD(DbContextOptions<ContextD> options) : DbContext(options);

    private sealed class NullResolver : IExpressionResolver
    {
        public System.Linq.Expressions.LambdaExpression? Resolve(ExpressionResolverContext context) => null;
    }

    // How an integration package extends the configuration: through the core interface, keeping the builder type.
    private static TBuilder AddIntegration<TBuilder>(TBuilder builder, Action onConfigure)
        where TBuilder : IAutoComputeBuilder
    {
        builder.AddExpressionResolver(new NullResolver());
        builder.ConfigureAnalyzer((_, _) => onConfigure());
        return builder;
    }

    // Service provider caching is on (the default), so both context types share EF Core's internal service provider.
    private static DbContextOptions<TContext> Options<TContext>(Action<IServiceProvider, ComputedExpressionAnalyzer> configure)
        where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        builder.UseSqlite("Data Source=:memory:").UseAutoCompute(c => c.ConfigureAnalyzer(configure));
        return builder.Options;
    }

    [Fact]
    public void ContextTypesSharingTheServiceProvider_EachUseTheirOwnConfiguration()
    {
        var configured = new List<string>();
        using var a = new ContextA(Options<ContextA>((_, _) => configured.Add("A")));
        using var b = new ContextB(Options<ContextB>((_, _) => configured.Add("B")));

        a.GetService<IModelSource>().Should().BeSameAs(b.GetService<IModelSource>());

        _ = a.Model;
        _ = b.Model;

        configured.Should().Contain("A").And.Contain("B");
    }

    [Fact]
    public void ConfigureAnalyzer_ReceivesTheServicesOfTheContext()
    {
        string? providerName = null;
        using var context = new ContextC(Options<ContextC>(
            (services, _) => providerName = services.GetRequiredService<IDatabaseProvider>().Name));

        _ = context.Model;

        providerName.Should().Be("Microsoft.EntityFrameworkCore.Sqlite");
    }

    [Fact]
    public void ConfiguringThroughIAutoComputeBuilder_AppliesToTheContext()
    {
        var configured = false;
        var builder = new DbContextOptionsBuilder<ContextD>();
        builder.UseSqlite("Data Source=:memory:")
            .UseAutoCompute(c => AddIntegration(c, () => configured = true).EnableBackfillInMigrations());
        using var context = new ContextD(builder.Options);

        _ = context.Model;

        configured.Should().BeTrue();
        var extension = builder.Options.FindExtension<ComputedOptionsExtension>()!;
        extension.ExpressionResolvers.Should().ContainSingle().Which.Should().BeOfType<NullResolver>();
        extension.EnableBackfillInMigrations.Should().BeTrue();
    }
}
