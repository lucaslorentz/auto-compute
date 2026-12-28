using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Explorer.Tests;

public class ConsistencySinceTests
{
    private class Plain
    {
        public int Id { get; set; }
        public DateTime Date { get; set; }
    }

    private class Zoned
    {
        public int Id { get; set; }
        public DateTime? Date { get; set; }
    }

    private class DatesContext(DbContextOptions<DatesContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Plain>();
            modelBuilder.Entity<Zoned>().Property(z => z.Date).HasColumnType("timestamp with time zone");
        }
    }

    [Theory]
    [InlineData(typeof(Plain), DateTimeKind.Unspecified)]
    [InlineData(typeof(Zoned), DateTimeKind.Utc)]
    public void Dates_take_the_form_of_the_columns(Type type, DateTimeKind kind)
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        using var context = new DatesContext(new DbContextOptionsBuilder<DatesContext>().UseSqlite(connection).Options);
        var entityType = context.Model.FindEntityType(type)!;

        AutoComputeExplorerConsistency.ConsistencySince(entityType, null).Kind.Should().Be(kind);
        AutoComputeExplorerConsistency.ConsistencySince(entityType, new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc))
            .Should().Be(new DateTime(2026, 5, 1)).And.Subject.Should().NotBeNull();
    }
}
