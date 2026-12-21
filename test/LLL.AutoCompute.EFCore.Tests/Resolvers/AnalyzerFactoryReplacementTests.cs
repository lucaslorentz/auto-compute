using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests.Resolvers;

public class AnalyzerFactoryReplacementTests
{
    public class Item
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public int Double { get; set; }
    }

    private sealed class ItemContext(DbContextOptions options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<Item>().ComputedProperty(i => i.Double, i => i.Value * 2);
    }

    public sealed class CountingFactory : IComputedExpressionAnalyzerFactory
    {
        public static int Created;

        public ComputedExpressionAnalyzer Create()
        {
            Interlocked.Increment(ref Created);
            return new ComputedExpressionAnalyzer().AddDefaults();
        }
    }

    [Fact]
    public void ReplaceService_ReplacesTheFactory_AndTheModelStillGetsTheEFCorePieces()
    {
        var builder = new DbContextOptionsBuilder<ItemContext>();
        builder.UseSqlite("Data Source=:memory:").UseAutoCompute()
            .ReplaceService<IComputedExpressionAnalyzerFactory, CountingFactory>();
        var before = CountingFactory.Created;

        using var context = new ItemContext(builder.Options);
        var model = context.Model;

        // The model builds, so the observed member locator and entity type resolver were added to the replaced analyzer.
        model.FindEntityType(typeof(Item)).Should().NotBeNull();
        CountingFactory.Created.Should().BeGreaterThan(before);
    }
}
