using AwesomeAssertions;
using ExpressiveSharp;
using LLL.AutoCompute.EFCore.Internal;
using LLL.AutoCompute.ExpressiveSharp;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LLL.AutoCompute.EFCore.Tests.Computeds.AttributeDeclared;

public class AcFluentExpressive
{
    public int Id { get; set; }
    public int N { get; set; }
    public int V { get; protected set; }

    [Expressive] public int CalculateDoubled() => N * 2;
}

public class AutoComputeExpressiveSharpTests
{
    private static DbContextOptions Options<TContext>(
        SqliteConnection connection,
        bool serviceProviderCaching = false,
        bool backfill = false,
        bool expressiveSharp = false,
        Action<ComputedOptionsBuilder>? configure = null) where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        builder.UseSqlite(connection).UseAutoCompute(c =>
        {
            if (expressiveSharp)
                c.AddExpressiveSharp();
            configure?.Invoke(c);
            if (backfill)
                c.EnableBackfillInMigrations();
        });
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

    [Fact]
    public async Task ExpressiveResolver_ExpandsNestedMembersRecursively()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcNestedExpressive>(
            Options<AcSingleEntityContext<AcNestedExpressive>>(connection, configure: c => c.AddExpressionResolver(new ExpressiveSharpExpressionResolver())));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcNestedExpressive { Id = 1, N = 1 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(24);    // ((1 + 10) + 1) * 2

        entity.N = 5;
        await context.SaveChangesAsync();
        entity.V.Should().Be(32);    // ((5 + 10) + 1) * 2
    }

    [Fact]
    public void AddExpressiveSharp_KeepsTheBuilderTypeForChaining()
    {
        var builder = new DbContextOptionsBuilder<AcSingleEntityContext<AcFluentExpressive>>();
        builder.UseSqlite("Data Source=:memory:").UseAutoCompute(c => c.AddExpressiveSharp().EnableBackfillInMigrations());

        var extension = builder.Options.FindExtension<ComputedOptionsExtension>()!;
        extension.ExpressionResolvers.Should().ContainSingle().Which.Should().BeOfType<ExpressiveSharpExpressionResolver>();
        extension.AnalyzerConfigurations.Should().ContainSingle();
        extension.EnableBackfillInMigrations.Should().BeTrue();
    }

    [Fact]
    public async Task AddExpressiveSharp_AttributeCanPointToAnExpressiveMember()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcNestedExpressive>(
            Options<AcSingleEntityContext<AcNestedExpressive>>(connection, expressiveSharp: true));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcNestedExpressive { Id = 1, N = 1 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(24);

        entity.N = 5;
        await context.SaveChangesAsync();
        entity.V.Should().Be(32);
    }

    [Fact]
    public async Task AddExpressiveSharp_ExpandsExpressiveMembersInFluentExpressions()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcFluentExpressive>(
            Options<AcSingleEntityContext<AcFluentExpressive>>(connection, expressiveSharp: true),
            b => b.Entity<AcFluentExpressive>().ComputedProperty(e => e.V, e => e.CalculateDoubled()));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcFluentExpressive { Id = 1, N = 4 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(8);

        entity.N = 10;
        await context.SaveChangesAsync();
        entity.V.Should().Be(20);
    }

    [Fact]
    public async Task WithoutAddExpressiveSharp_AFluentExpressionCallingAnExpressiveMemberIsOpaque()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcFluentExpressive>(
            Options<AcSingleEntityContext<AcFluentExpressive>>(connection),
            b => b.Entity<AcFluentExpressive>().ComputedProperty(e => e.V, e => e.CalculateDoubled()));

        var build = () => context.Model;

        build.Should().Throw<Exception>().Which.ToString().Should().Contain("doesn't have observed members");
    }

    [Fact]
    public async Task ContextsWithAndWithoutAddExpressiveSharp_DoNotShareTheServiceProviderOrTheModel()
    {
        await using var connection = await Open();

        using (var with = new AcSingleEntityContext<AcOverloaded>(
            Options<AcSingleEntityContext<AcOverloaded>>(connection, serviceProviderCaching: true, expressiveSharp: true)))
            with.Model.GetEntityTypes().Should().NotBeEmpty();

        using var without = new AcSingleEntityContext<AcOverloaded>(
            Options<AcSingleEntityContext<AcOverloaded>>(connection, serviceProviderCaching: true));
        var build = () => without.Model;
        build.Should().Throw<Exception>().Which.ToString().Should().Contain("no expression resolver handles");
    }

    [Fact]
    public async Task ContextsWithDifferentResolvers_DoNotShareTheServiceProviderOrTheModel()
    {
        await using var connection = await Open();

        // Same context type, service provider caching ON (the default): the first model must not leak to the second.
        using (var withResolver = new AcSingleEntityContext<AcOverloaded>(
            Options<AcSingleEntityContext<AcOverloaded>>(connection, serviceProviderCaching: true, configure: c => c.AddExpressionResolver(new ExpressiveSharpExpressionResolver()))))
            withResolver.Model.GetEntityTypes().Should().NotBeEmpty();

        using var withoutResolver = new AcSingleEntityContext<AcOverloaded>(
            Options<AcSingleEntityContext<AcOverloaded>>(connection, serviceProviderCaching: true));
        var build = () => withoutResolver.Model;
        build.Should().Throw<Exception>().Which.ToString().Should().Contain("no expression resolver handles");
    }

}
