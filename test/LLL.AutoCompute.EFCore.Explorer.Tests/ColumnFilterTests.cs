using LLL.AutoCompute.EFCore.Explorer.Internal;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Explorer.Tests;

public sealed class ColumnFilterTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    private class Country
    {
        public string Id { get; set; } = "";
    }

    private class City
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string CountryId { get; set; } = "";
        public Country? Country { get; set; }
    }

    private class MapContext(DbContextOptions<MapContext> options) : DbContext(options)
    {
        public DbSet<City> Cities => Set<City>();
    }

    [Theory]
    [InlineData("CountryId", "1", 1)]
    [InlineData("Country", "1", 1)]
    [InlineData("Name", "Port", 0)]
    [InlineData("Name_contains", "ort", 2)]
    [InlineData("Name_startswith", "Port", 1)]
    [InlineData("Name_endswith", "Port", 1)]
    public async Task A_text_filter_is_an_equality_unless_asked_otherwise(string column, string value, int expected)
    {
        _connection.Open();
        var builder = new DbContextOptionsBuilder<MapContext>();
        builder.UseSqlite(_connection).UseAutoCompute();
        using var context = new MapContext(builder.Options);
        await context.Database.EnsureCreatedAsync();
        context.AddRange(
            new City { Name = "Porto", Country = new Country { Id = "1" } },
            new City { Name = "Newport", Country = new Country { Id = "10" } });
        context.Cities.Local.First(c => c.Name == "Newport").Name = "New Port";
        await context.SaveChangesAsync();

        var list = await AutoComputeExplorerHelper.GetPaginatedList(context, context.Model.FindEntityType(typeof(City))!,
            context.Cities, null, 10, "Id", new() { [column] = value }, null, null, false, _ => false);

        list.Entities.Should().HaveCount(expected);
    }

    public void Dispose() => _connection.Dispose();
}
