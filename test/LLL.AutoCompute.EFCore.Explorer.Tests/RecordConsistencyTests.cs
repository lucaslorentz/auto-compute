using AwesomeAssertions;
using LLL.AutoCompute.EFCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Explorer.Tests;

public class RecordConsistencyTests
{
    private class Parent
    {
        public int Id { get; set; }
        public int ChildCount { get; private set; }
        public List<Child> Children { get; set; } = [];
    }

    private class Child
    {
        public int Id { get; set; }
    }

    private class FamilyContext(DbContextOptions<FamilyContext> options) : DbContext(options)
    {
        public DbSet<Parent> Parents => Set<Parent>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Parent>().ComputedProperty(p => p.ChildCount, p => p.Children.Count);
    }

    [Fact]
    public async Task Listed_records_are_checked_against_their_related_ones()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var builder = new DbContextOptionsBuilder<FamilyContext>();
        builder.UseSqlite(connection).UseAutoCompute();
        var options = builder.Options;

        using (var seeding = new FamilyContext(options))
        {
            seeding.Database.EnsureCreated();
            seeding.Add(new Parent { Children = [new Child(), new Child()] });
            await seeding.SaveChangesAsync();
        }

        // Nothing is loaded yet, as when a page of records is listed
        using var context = new FamilyContext(options);
        var page = await AutoComputeExplorerHelper.GetPaginatedList(context, context.Model.FindEntityType(typeof(Parent))!,
            context.Parents, null, 10, "Id,ChildCount", [], null, null, false, _ => false);

        var record = page.Entities.Single();
        record.ComputedValues["ChildCount"].GetInt32().Should().Be(2);
        record.MembersConsistency["ChildCount"].GetBoolean().Should().BeTrue();
    }
}
