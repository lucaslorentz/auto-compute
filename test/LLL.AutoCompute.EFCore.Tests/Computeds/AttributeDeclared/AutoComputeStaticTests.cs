using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Tests.Computeds.AttributeDeclared;

/// <summary>[AutoCompute] with static expressions and hand-written expression modifiers: no generator package involved.</summary>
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
    public async Task StaticFieldPropertyAndMethod_NeedNoIntegration()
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
    public void InstanceMemberThatNothingExpands_FailsWithGuidance()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var context = new AcSingleEntityContext<AcNotExpressive>(Options<AcSingleEntityContext<AcNotExpressive>>(connection));
        var build = () => context.Model;
        build.Should().Throw<Exception>().Which.ToString()
            .Should().Contain("nothing expanded 'Calc'")
            .And.Contain("AddExpressiveSharp()")
            .And.Contain("ConfigureAnalyzer");
    }

    [Fact]
    public async Task ExpressionModifier_CanExpandTheInstanceMember()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcCustomExpanded>(
            Options<AcSingleEntityContext<AcCustomExpanded>>(connection, configure: c => c.ConfigureAnalyzer(
                (_, analyzer) => analyzer.AddExpressionModifier(MagicExpander.Expand))));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcCustomExpanded { Id = 1, Seed = 2 };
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

    [Fact]
    public void StaticMemberThatIsNotAnExpression_ThrowsClearError()
        => ((Action)(() => BuildModel<AcStaticNotExpression>())).Should().Throw<Exception>()
            .Which.ToString().Should().Contain("must be an Expression<Func<AcStaticNotExpression, ...>>, but it is Int32");

    [Fact]
    public void StaticMemberReturningNull_ThrowsClearError()
        => ((Action)(() => BuildModel<AcStaticNull>())).Should().Throw<Exception>()
            .Which.ToString().Should().Contain("returned null");

    [Fact]
    public void InstanceMemberOfAnotherType_ThrowsClearError()
        => ((Action)(() => BuildModel<AcOtherTypeInstance>())).Should().Throw<Exception>()
            .Which.ToString().Should().Contain("is an instance member of 'AcOtherTypeInstanceCalcs', not of the entity");
}
