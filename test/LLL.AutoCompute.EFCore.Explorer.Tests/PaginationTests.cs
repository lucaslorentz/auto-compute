using LLL.AutoCompute.EFCore.Explorer.Internal;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Explorer.Tests;

public class PaginationTests : IDisposable
{
    private class Item
    {
        public int Id { get; set; }
        public int? Rank { get; set; }
    }

    private class ItemsContext(DbContextOptions<ItemsContext> options) : DbContext(options)
    {
        public DbSet<Item> Items => Set<Item>();
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ItemsContext _context;

    // Repeated and missing values, in an order unrelated to the key
    private static readonly int?[] Ranks = [5, 1, null, 5, 3, 1, null, 5, 2, 4, 1];

    public PaginationTests()
    {
        _connection.Open();
        _context = new ItemsContext(new DbContextOptionsBuilder<ItemsContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _context.AddRange(Ranks.Select((rank, i) => new Item { Id = i + 1, Rank = rank }));
        _context.SaveChanges();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("Id", false)]
    [InlineData("Id", true)]
    [InlineData("Rank", false)]
    [InlineData("Rank", true)]
    public async Task Pages_show_every_record_once_and_in_order(string? sortBy, bool descending)
    {
        var shown = new List<int>();
        string? token = null;
        do
        {
            var page = await AutoComputeExplorerHelper.GetPaginatedList(_context, _context.Model.FindEntityType(typeof(Item))!,
                _context.Items, token, 3, "Id", [], null, sortBy, descending, _ => false);
            shown.AddRange(page.Entities.Select(e => (int)e.Id));
            token = page.NextPageToken as string;
        } while (token is not null && shown.Count <= Ranks.Length);

        var items = _context.Items.AsEnumerable();
        var expected = sortBy == "Rank"
            ? (descending ? items.OrderByDescending(i => i.Rank) : items.OrderBy(i => i.Rank)).ThenBy(i => i.Id)
            : descending ? items.OrderByDescending(i => i.Id) : items.OrderBy(i => i.Id);

        shown.Should().Equal(expected.Select(i => i.Id));
    }
}
