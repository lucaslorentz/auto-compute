using LLL.AutoCompute.EFCore.Explorer.Internal;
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

    private class Team
    {
        public int Id { get; set; }
        public List<Player> Players { get; set; } = [];
        public Player? Captain { get; private set; }
    }

    private class Player
    {
        public int Id { get; set; }
        public int Points { get; set; }
        public Team? Team { get; set; }
    }

    private class TeamContext(DbContextOptions<TeamContext> options, int factor) : DbContext(options)
    {
        public int Factor { get; } = factor;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Player>().Property<int>("Doubled").AutoCompute((Player p) => p.Points * 2);
            modelBuilder.Entity<Team>().HasMany(t => t.Players).WithOne(p => p.Team).HasForeignKey("TeamId");
            modelBuilder.Entity<Team>().HasOne(t => t.Captain).WithMany().HasForeignKey("CaptainId");
            modelBuilder.Entity<Team>().Navigation(t => t.Captain)
                .AutoCompute((Team t) => t.Players.Where(p => p.Points > 10).FirstOrDefault());
        }
    }

    [Theory]
    [InlineData(typeof(Player), "Doubled")]
    [InlineData(typeof(Team), "Captain")]
    public async Task Shadow_properties_and_empty_references_can_be_checked(Type type, string member)
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var builder = new DbContextOptionsBuilder<TeamContext>();
        builder.UseSqlite(connection).UseAutoCompute();

        using (var seeding = new TeamContext(builder.Options, 2))
        {
            seeding.Database.EnsureCreated();
            seeding.Add(new Team { Players = [new Player { Points = 3 }] });
            await seeding.SaveChangesAsync();
        }

        using var context = new TeamContext(builder.Options, 2);
        var entity = await AutoComputeExplorerHelper.FindAsync(context, context.Model.FindEntityType(type)!, "1");

        var model = await AutoComputeExplorerHelper.EntityToModel(context, entity!, null, _ => false);

        model.MembersConsistency[member].ToString().Should().Be("True");
    }

    [Fact]
    public async Task A_wrong_computed_reference_says_which_record_it_should_point_to()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var builder = new DbContextOptionsBuilder<TeamContext>();
        builder.UseSqlite(connection).UseAutoCompute();

        using (var seeding = new TeamContext(builder.Options, 2))
        {
            seeding.Database.EnsureCreated();
            seeding.Add(new Team { Players = [new Player { Points = 3 }] });
            await seeding.SaveChangesAsync();
            await seeding.Database.ExecuteSqlRawAsync("UPDATE Player SET Points = 20");
        }

        using var context = new TeamContext(builder.Options, 2);
        var entity = await AutoComputeExplorerHelper.FindAsync(context, context.Model.FindEntityType(typeof(Team))!, "1");

        var model = await AutoComputeExplorerHelper.EntityToModel(context, entity!, null, _ => false);

        model.MembersConsistency["Captain"].GetBoolean().Should().BeFalse();
        model.ReferenceValues.Should().NotContainKey("Captain");
        model.ComputedValues["Captain"].GetProperty("id").GetInt32().Should().Be(1);
    }

    private class Counter
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public int Result { get; private set; }
    }

    private class Doubling(DbContextOptions<Doubling> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<Counter>().ComputedProperty(c => c.Result, c => c.Value * 2);
    }

    private class Tripling(DbContextOptions<Tripling> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<Counter>().ComputedProperty(c => c.Result, c => c.Value * 3);
    }

    [Fact]
    public async Task Two_contexts_with_the_same_entity_keep_their_own_expressions()
    {
        foreach (var (create, expected) in new (Func<SqliteConnection, DbContext>, int)[]
        {
            (c => new Doubling((DbContextOptions<Doubling>)new DbContextOptionsBuilder<Doubling>().UseSqlite(c).UseAutoCompute().Options), 20),
            (c => new Tripling((DbContextOptions<Tripling>)new DbContextOptionsBuilder<Tripling>().UseSqlite(c).UseAutoCompute().Options), 30),
        })
        {
            using var connection = new SqliteConnection("DataSource=:memory:");
            connection.Open();
            using var context = create(connection);
            context.Database.EnsureCreated();
            var counter = new Counter { Value = 10 };
            context.Add(counter);
            await context.SaveChangesAsync();

            var model = await AutoComputeExplorerHelper.EntityToModel(context, counter, null, _ => false);

            model.ComputedValues["Result"].GetInt32().Should().Be(expected);
        }
    }
}
