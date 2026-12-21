using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Tests.Computeds.AttributeDeclared;

/// <summary>[AutoCompute] with static expressions and hand-written resolvers: no generator package involved.</summary>
public class AutoComputeStaticTests
{
    private static DbContextOptions Options<TContext>(
        SqliteConnection connection,
        bool serviceProviderCaching = false,
        Action<ComputedOptionsBuilder>? configure = null) where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        builder.UseSqlite(connection).UseAutoCompute(c => configure?.Invoke(c));
        if (!serviceProviderCaching)
            builder.EnableServiceProviderCaching(false);
        return builder.Options;
    }

    private static async Task<SqliteConnection> Open()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        return connection;
    }

    private static IModel BuildModel<TEntity>() where TEntity : class
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var context = new AcSingleEntityContext<TEntity>(Options<AcSingleEntityContext<TEntity>>(connection));
        return context.Model;
    }

    [Fact]
    public async Task StaticFieldPropertyAndMethod_NeedNoResolver()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcStaticFlavours>(Options<AcSingleEntityContext<AcStaticFlavours>>(connection));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcStaticFlavours { Id = 1, Name = "abcd", N = 5 };
        context.Add(entity);
        await context.SaveChangesAsync();
        (entity.A, entity.B, entity.C).Should().Be((10, 6, 4));

        entity.N = 7;
        entity.Name = "ab";
        await context.SaveChangesAsync();
        (entity.A, entity.B, entity.C).Should().Be((14, 8, 2));
    }

    [Fact]
    public void InstanceMemberWithoutAResolver_FailsWithGuidance()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var context = new AcSingleEntityContext<AcNotExpressive>(Options<AcSingleEntityContext<AcNotExpressive>>(connection));
        var build = () => context.Model;
        build.Should().Throw<Exception>().Which.ToString()
            .Should().Contain("no expression resolver handles")
            .And.Contain("AddExpressionResolver");
    }

    [Fact]
    public void ResolverThatDeclinesEverything_FailsWithGuidance()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var context = new AcSingleEntityContext<AcNotExpressive>(
            Options<AcSingleEntityContext<AcNotExpressive>>(connection, configure: c => c.AddExpressionResolver<FakeResolver>()));
        var build = () => context.Model;
        build.Should().Throw<Exception>().Which.ToString().Should().Contain("no expression resolver handles");
    }

    [Fact]
    public void ResolverReturningTheOpaqueCall_FailsSayingNothingGeneratedTheExpression()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var context = new AcSingleEntityContext<AcNotExpressive>(
            Options<AcSingleEntityContext<AcNotExpressive>>(connection, configure: c => c.AddExpressionResolver<OpaqueResolver>()));
        var build = () => context.Model;
        build.Should().Throw<Exception>().Which.ToString().Should().Contain("has no generated expression");
    }

    [Fact]
    public async Task CustomResolver_SuppliesTheExpression()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcCustomResolved>(
            Options<AcSingleEntityContext<AcCustomResolved>>(connection, configure: c => c.AddExpressionResolver<FakeResolver>()));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcCustomResolved { Id = 1, Seed = 2 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(42);

        entity.Seed = 10;
        await context.SaveChangesAsync();
        entity.V.Should().Be(50);
    }

    [Fact]
    public async Task MemberDeclaredByAnotherType_IsFoundThroughDeclaringType()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcOtherType>(
            Options<AcSingleEntityContext<AcOtherType>>(connection));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcOtherType { Id = 1, N = 4 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(12);
    }

    [Fact]
    public async Task MemberMissingFromTheDeclaringType_FailsNamingThatType()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcOtherTypeMissing>(
            Options<AcSingleEntityContext<AcOtherTypeMissing>>(connection));

        var build = () => context.Model;

        build.Should().Throw<Exception>().Which.ToString()
            .Should().Contain("no method, property or field named 'Missing' was found on 'AcOtherTypeCalcs'");
    }

    [Fact]
    public async Task ResolverCanInterpretTheNameWithoutAnyMember()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcResolverOwnsLookup>(
            Options<AcSingleEntityContext<AcResolverOwnsLookup>>(connection, configure: c => c.AddExpressionResolver<FakeResolver>()));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcResolverOwnsLookup { Id = 1, Seed = 2 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(42);
    }

    [Fact]
    public async Task FluentExpression_WinsOverTheAttribute()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcPrecedence>(
            Options<AcSingleEntityContext<AcPrecedence>>(connection),
            b => b.Entity<AcPrecedence>().Property(e => e.V).AutoCompute<AcPrecedence, int>(e => e.N * 10));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcPrecedence { Id = 1, N = 4 };

        context.Add(entity);
        await context.SaveChangesAsync();

        entity.V.Should().Be(40);
    }

    [Fact]
    public async Task ExpressionModifiers_ApplyToAttributeDeclaredComputeds()
    {
        await using var connection = await Open();
        var builder = new DbContextOptionsBuilder<AcSingleEntityContext<AcModified>>();
        builder.UseSqlite(connection).EnableServiceProviderCaching(false).UseAutoCompute(c => c.ConfigureAnalyzer(
            (_, analyzer) => analyzer.AddExpressionModifier(expression =>
            {
                var lambda = (System.Linq.Expressions.LambdaExpression)expression;
                return System.Linq.Expressions.Expression.Lambda(
                    System.Linq.Expressions.Expression.Add(lambda.Body, System.Linq.Expressions.Expression.Constant(100)),
                    lambda.Parameters);
            })));
        await using var context = new AcSingleEntityContext<AcModified>(builder.Options);
        await context.Database.EnsureCreatedAsync();
        var entity = new AcModified { Id = 1, N = 5 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(105);

        entity.N = 7;
        await context.SaveChangesAsync();
        entity.V.Should().Be(107);
    }

    [Fact]
    public void MissingMember_ThrowsClearError()
        => ((Action)(() => BuildModel<AcMissingMember>())).Should().Throw<Exception>()
            .Which.ToString().Should().Contain("no method, property or field named 'DoesNotExist'");

    [Fact]
    public void StaticMemberOfWrongType_ThrowsClearError()
        => ((Action)(() => BuildModel<AcWrongStaticType>())).Should().Throw<Exception>()
            .Which.ToString().Should().Contain("returns Int64 but the property is Int32");
}
