using AwesomeAssertions;
using ExpressiveSharp;
using LLL.AutoCompute.EFCore.Explorer.Internal;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Explorer.Tests;

public class MethodFilterTests
{
    public class Ticket
    {
        public int Id { get; set; }
        public int Price { get; set; }

        [Expressive]
        public int DoublePrice() => Price * 2;

        public void Cancel() => Price = 0;

        public int NextPrice() => ++Price;
    }

    public class Venue
    {
        public int Id { get; set; }

        public override string ToString() => "Venue " + Id;
    }

    private class TicketContext(DbContextOptions<TicketContext> options) : DbContext(options)
    {
        public DbSet<Ticket> Tickets => Set<Ticket>();
    }

    [Fact]
    public void By_default_only_methods_that_calculate_a_value_are_shown()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        var builder = new DbContextOptionsBuilder<TicketContext>();
        builder.UseSqlite(connection).UseAutoCompute(c => c.AddExpressiveSharp());
        using var context = new TicketContext(builder.Options);

        var filter = AutoComputeExplorerHelper.DefaultMethodFilter(context);

        typeof(Ticket).GetMethods().Where(filter).Select(m => m.Name)
            .Should().BeEquivalentTo("DoublePrice");
        // The default ToString only names the type
        typeof(Venue).GetMethods().Where(filter).Select(m => m.Name).Should().BeEquivalentTo("ToString");
    }
}
