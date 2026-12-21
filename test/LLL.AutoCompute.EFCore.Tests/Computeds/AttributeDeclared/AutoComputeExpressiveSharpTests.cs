using AwesomeAssertions;
using LLL.AutoCompute.ExpressiveSharp;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LLL.AutoCompute.EFCore.Tests.Computeds.AttributeDeclared;

public class AutoComputeExpressiveSharpTests
{
    private static DbContextOptions Options<TContext>(
        SqliteConnection connection,
        bool serviceProviderCaching = false,
        bool backfill = false,
        Action<ComputedOptionsBuilder>? configure = null) where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        builder.UseSqlite(connection).UseAutoCompute(c =>
        {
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
            Options<AcSingleEntityContext<AcNestedExpressive>>(connection, configure: c => c.AddExpressionResolver<ExpressiveSharpExpressionResolver>()));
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
    public async Task ContextsWithDifferentResolvers_DoNotShareTheServiceProviderOrTheModel()
    {
        await using var connection = await Open();

        // Same context type, service provider caching ON (the default): the first model must not leak to the second.
        using (var withResolver = new AcSingleEntityContext<AcOverloaded>(
            Options<AcSingleEntityContext<AcOverloaded>>(connection, serviceProviderCaching: true, configure: c => c.AddExpressionResolver<ExpressiveSharpExpressionResolver>())))
            withResolver.Model.GetEntityTypes().Should().NotBeEmpty();

        using var withoutResolver = new AcSingleEntityContext<AcOverloaded>(
            Options<AcSingleEntityContext<AcOverloaded>>(connection, serviceProviderCaching: true));
        var build = () => withoutResolver.Model;
        build.Should().Throw<Exception>().Which.ToString().Should().Contain("no expression resolver handles");
    }

}
