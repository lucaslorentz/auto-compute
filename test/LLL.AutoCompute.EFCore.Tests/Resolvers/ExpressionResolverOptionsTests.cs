using System.Linq.Expressions;
using AwesomeAssertions;
using LLL.AutoCompute.EFCore.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LLL.AutoCompute.EFCore.Tests.Resolvers;

public class ExpressionResolverOptionsTests
{
    private sealed class ResolverA : IExpressionResolver
    {
        public LambdaExpression? Resolve(System.Reflection.MemberInfo member, Type type) => null;
    }

    private sealed class ResolverB : IExpressionResolver
    {
        public LambdaExpression? Resolve(System.Reflection.MemberInfo member, Type type) => null;
    }

    private sealed class EmptyContext(DbContextOptions options) : DbContext(options);

    // Service provider caching is on (the default): that is what makes sharing possible.
    private static EmptyContext Create(bool backfill = false, params IExpressionResolver[] resolvers)
    {
        var builder = new DbContextOptionsBuilder<EmptyContext>();
        builder.UseSqlite("Data Source=:memory:").UseAutoCompute(c =>
        {
            foreach (var resolver in resolvers)
                c.AddExpressionResolver(resolver);
            if (backfill)
                c.EnableBackfillInMigrations();
        });
        return new EmptyContext(builder.Options);
    }

    // A singleton of EF's internal service provider: the same instance means the provider is shared.
    private static object ProviderMarker(DbContext context) => context.GetService<IModelSource>();

    [Fact]
    public void SameResolverTypes_ShareTheInternalServiceProvider()
    {
        using var first = Create(resolvers: new ResolverA());
        using var second = Create(resolvers: new ResolverA());

        ProviderMarker(first).Should().BeSameAs(ProviderMarker(second));
    }

    [Fact]
    public void DifferentResolverTypes_UseDifferentInternalServiceProviders()
    {
        using var withA = Create(resolvers: new ResolverA());
        using var withB = Create(resolvers: new ResolverB());
        using var withBoth = Create(resolvers: [new ResolverA(), new ResolverB()]);
        using var withNone = Create();

        new[] { ProviderMarker(withA), ProviderMarker(withB), ProviderMarker(withBoth), ProviderMarker(withNone) }
            .Distinct().Should().HaveCount(4);
    }

    [Fact]
    public void RegisteringTheSameResolverTypeTwice_KeepsTheFirst()
    {
        var builder = new DbContextOptionsBuilder<EmptyContext>();
        var first = new ResolverA();
        builder.UseSqlite("Data Source=:memory:")
            .UseAutoCompute(c => c.AddExpressionResolver(first).AddExpressionResolver(new ResolverA()).AddExpressionResolver(new ResolverB()));

        var resolvers = builder.Options.FindExtension<ComputedOptionsExtension>()!.ExpressionResolvers;

        resolvers.Should().HaveCount(2);
        resolvers[0].Should().BeSameAs(first);
    }
}
