using LLL.AutoCompute.EFCore.Explorer.Internal;
using AwesomeAssertions;
using LLL.AutoCompute.EFCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Explorer.Tests;

public class InconsistentRecordsTests
{
    private class Parent
    {
        public int Id { get; set; }
        public List<Child> Children { get; set; } = [];
        public List<Copy> Copies { get; private set; } = [];
    }

    private class Child
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public Parent Parent { get; set; } = null!;
    }

    private class Copy
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public Parent Parent { get; set; } = null!;
    }

    private class FamilyContext(DbContextOptions<FamilyContext> options) : DbContext(options)
    {
        public DbSet<Parent> Parents => Set<Parent>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Parent>().HasMany(p => p.Children).WithOne(c => c.Parent);
            modelBuilder.Entity<Parent>().HasMany(p => p.Copies).WithOne(c => c.Parent);
            modelBuilder.Entity<Parent>().ComputedNavigation(
                p => p.Copies,
                p => p.Children.Select(c => new Copy { Value = c.Value }).ToList(),
                configure: c => c.ReuseItemsByKey(x => new { x.Value }));
        }
    }

    [Theory]
    [InlineData("Copies")]
    [InlineData(AutoComputeExplorerConsistency.AnyMember)]
    public async Task Computed_navigations_can_be_listed_as_inconsistent(string member)
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var builder = new DbContextOptionsBuilder<FamilyContext>();
        builder.UseSqlite(connection).UseAutoCompute();

        using var context = new FamilyContext(builder.Options);
        context.Database.EnsureCreated();
        context.AddRange(new Parent { Children = [new Child { Value = 1 }] }, new Parent { Children = [new Child { Value = 2 }] });
        await context.SaveChangesAsync();
        await context.Database.ExecuteSqlRawAsync("UPDATE Copy SET Value = 9 WHERE Value = 2");

        var entityType = context.Model.FindEntityType(typeof(Parent))!;
        var wrong = AutoComputeExplorerConsistency.Inconsistent(context, entityType, member, new DateTime(1900, 1, 1))!;

        wrong.Cast<Parent>().Select(p => p.Id).ToList().Should().Equal(2);

        // And each listed record says so, checked on its own, also where queries are not tracked by default
        context.ChangeTracker.Clear();
        context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        var page = await AutoComputeExplorerHelper.GetPaginatedList(context, entityType, context.Parents, null, 10, "Id",
            [], null, null, false, _ => false, (parent, model) => AutoComputeExplorerConsistency.Mark(context, parent, model, default));
        page.Entities.Should().OnlyContain(e => e.Failed == 0);
        var marked = page.Entities.Where(e => e.Wrong!.Length > 0).Select(e => (int)e.Id);

        marked.Should().Equal(2);
    }
}
