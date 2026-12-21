using System.Linq.Expressions;
using AwesomeAssertions;
using LLL.AutoCompute.EFCore.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LLL.AutoCompute.EFCore.Tests.Resolvers;

public class ExpressionResolverOptionsTests
{
    public sealed class ResolverA : IExpressionResolver
    {
        public LambdaExpression? Resolve(ExpressionResolverContext context) => null;
    }

    public sealed class ResolverB : IExpressionResolver
    {
        public LambdaExpression? Resolve(ExpressionResolverContext context) => null;
    }

    public sealed class ConfiguratorA : IAnalyzerConfigurator
    {
        public void Configure(ComputedExpressionAnalyzer analyzer)
        {
        }
    }

    public sealed class ConfiguratorB : IAnalyzerConfigurator
    {
        public void Configure(ComputedExpressionAnalyzer analyzer)
        {
        }
    }

    private sealed class EmptyContext(DbContextOptions options) : DbContext(options);

    // Service provider caching is on (the default): that is what makes sharing possible.
    private static EmptyContext Create(Action<ComputedOptionsBuilder>? configure = null)
    {
        var builder = new DbContextOptionsBuilder<EmptyContext>();
        builder.UseSqlite("Data Source=:memory:").UseAutoCompute(c => configure?.Invoke(c));
        return new EmptyContext(builder.Options);
    }

    // A singleton of EF's internal service provider: the same instance means the provider is shared.
    private static object ProviderMarker(DbContext context) => context.GetService<IModelSource>();

    [Fact]
    public void SameResolverTypes_ShareTheInternalServiceProvider()
    {
        using var first = Create(c => c.AddExpressionResolver<ResolverA>());
        using var second = Create(c => c.AddExpressionResolver<ResolverA>());

        ProviderMarker(first).Should().BeSameAs(ProviderMarker(second));
    }

    [Fact]
    public void DifferentResolverTypes_UseDifferentInternalServiceProviders()
    {
        using var withA = Create(c => c.AddExpressionResolver<ResolverA>());
        using var withB = Create(c => c.AddExpressionResolver<ResolverB>());
        using var withBoth = Create(c => c.AddExpressionResolver<ResolverA>().AddExpressionResolver<ResolverB>());
        using var withNone = Create();

        new[] { ProviderMarker(withA), ProviderMarker(withB), ProviderMarker(withBoth), ProviderMarker(withNone) }
            .Distinct().Should().HaveCount(4);
    }

    [Fact]
    public void SameAnalyzerConfiguratorTypes_ShareTheInternalServiceProvider()
    {
        using var first = Create(c => c.ConfigureAnalyzer<ConfiguratorA>());
        using var second = Create(c => c.ConfigureAnalyzer<ConfiguratorA>());

        ProviderMarker(first).Should().BeSameAs(ProviderMarker(second));
    }

    [Fact]
    public void DifferentAnalyzerConfiguratorTypes_UseDifferentInternalServiceProviders()
    {
        using var withA = Create(c => c.ConfigureAnalyzer<ConfiguratorA>());
        using var withB = Create(c => c.ConfigureAnalyzer<ConfiguratorB>());
        using var withNone = Create();

        new[] { ProviderMarker(withA), ProviderMarker(withB), ProviderMarker(withNone) }
            .Distinct().Should().HaveCount(3);
    }

    [Fact]
    public void ResolverAndConfiguratorOfTheSameType_AreNotConfusedInTheKey()
    {
        using var asResolver = Create(c => c.AddExpressionResolver<ResolverA>());
        using var asConfigurator = Create(c => c.ConfigureAnalyzer<ConfiguratorA>());

        ProviderMarker(asResolver).Should().NotBeSameAs(ProviderMarker(asConfigurator));
    }

    [Fact]
    public void RegisteringTheSameTypesTwice_IsIgnored()
    {
        var builder = new DbContextOptionsBuilder<EmptyContext>();
        builder.UseSqlite("Data Source=:memory:")
            .UseAutoCompute(c => c
                .AddExpressionResolver<ResolverA>().AddExpressionResolver<ResolverA>().AddExpressionResolver<ResolverB>()
                .ConfigureAnalyzer<ConfiguratorA>().ConfigureAnalyzer<ConfiguratorA>());

        var extension = builder.Options.FindExtension<ComputedOptionsExtension>()!;

        extension.ResolverTypes.Should().Equal(typeof(ResolverA), typeof(ResolverB));
        extension.AnalyzerConfiguratorTypes.Should().Equal(typeof(ConfiguratorA));
    }
}
