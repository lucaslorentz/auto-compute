using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LLL.AutoCompute.EFCore.Tests.Options;

public class ServiceProviderCacheKeyTests
{
    private sealed class EmptyContext(DbContextOptions options) : DbContext(options);

    // Service provider caching is on (the default): that is what makes sharing possible.
    private static EmptyContext Create(bool backfill)
    {
        var builder = new DbContextOptionsBuilder<EmptyContext>();
        builder.UseSqlite("Data Source=:memory:").UseAutoCompute(c =>
        {
            if (backfill)
                c.EnableBackfillInMigrations();
        });
        return new EmptyContext(builder.Options);
    }

    // A singleton of EF Core's internal service provider: the same instance means the provider is shared.
    private static object ProviderMarker(DbContext context) => context.GetService<IModelSource>();

    [Fact]
    public void ContextsWithTheSameOptions_ShareTheInternalServiceProvider()
    {
        using var first = Create(backfill: true);
        using var second = Create(backfill: true);

        ProviderMarker(first).Should().BeSameAs(ProviderMarker(second));
    }

    [Fact]
    public void ContextsWithAndWithoutBackfill_DoNotShareTheInternalServiceProvider_AndEachGetsItsOwnMigrationsDiffer()
    {
        using var plain = Create(backfill: false);
        using var withBackfill = Create(backfill: true);

        ProviderMarker(plain).Should().NotBeSameAs(ProviderMarker(withBackfill));
        plain.GetService<IMigrationsModelDiffer>().GetType().Name.Should().NotBe("AutoComputeMigrationsModelDiffer");
        withBackfill.GetService<IMigrationsModelDiffer>().GetType().Name.Should().Be("AutoComputeMigrationsModelDiffer");
    }
}
