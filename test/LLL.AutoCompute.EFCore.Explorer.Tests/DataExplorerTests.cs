using LLL.AutoCompute.EFCore.Explorer.Internal;
using AwesomeAssertions;
using LLL.AutoCompute.EFCore.Explorer.Internal.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Explorer.Tests;

public sealed class DataExplorerTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    private class Shelf
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int BookCount { get; private set; }
        public List<Book> Books { get; set; } = [];

        public override string ToString() => Name;
    }

    private class Isbn
    {
        public string Code { get; set; } = "";
    }

    private class Book
    {
        public int Id { get; set; }
        public Isbn? Isbn { get; set; }
        public Shelf? Shelf { get; set; }
        // Many-to-many without the other side
        public List<Tag> Tags { get; set; } = [];
    }

    private class Tag
    {
        public int Id { get; set; }
    }

    private class Review
    {
        public int Id { get; set; }
        public Book? Book { get; set; }
    }

    private class LibraryContext(DbContextOptions<LibraryContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Shelf>().ComputedProperty(s => s.BookCount, s => s.Books.Count);
            modelBuilder.Entity<Review>();
            modelBuilder.Entity<Book>().HasMany(b => b.Tags).WithMany();
            modelBuilder.Entity<Book>().OwnsOne(b => b.Isbn);
        }
    }

    [Fact]
    public async Task A_record_has_its_text_relationships_and_wrong_computeds()
    {
        using var context = await CreateLibrary();
        await context.Database.ExecuteSqlRawAsync("UPDATE Shelf SET BookCount = 7");

        var model = await ModelOf(context, typeof(Shelf), "1", ["BookCount", "Books", "ToString()"]);

        model.MethodValues["ToString()"].GetString().Should().Be("Poetry");
        model.ReferenceValues["Books"]!.Count.Should().Be(2);
        model.MembersConsistency["BookCount"].GetBoolean().Should().BeFalse();
        model.ComputedValues["BookCount"].GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task A_reference_and_a_many_to_many_without_inverse_are_listed()
    {
        using var context = await CreateLibrary();

        var model = await ModelOf(context, typeof(Book), "1");

        model.ReferenceValues["Shelf"]!.ToStringValue.Should().Be("Poetry");
        model.ReferenceValues["Tags"]!.Count.Should().Be(1);
    }

    [Fact]
    public async Task A_reference_to_a_type_that_does_not_override_ToString_has_no_text()
    {
        using var context = await CreateLibrary();
        context.Add(new Review { Book = new Book() });
        await context.SaveChangesAsync();

        var model = await ModelOf(context, typeof(Review), "1");

        model.ReferenceValues["Book"]!.ToStringValue.Should().BeNull();
    }

    [Fact]
    public async Task The_schema_has_many_to_many_navigations_and_tells_the_owned_ones()
    {
        using var context = await CreateLibrary();

        var schema = await AutoComputeExplorerHelper.MapEntityType(
            context.Model.FindEntityType(typeof(Book))!, context, _ => false);

        schema.Navigations.Select(n => (n.Name, n.IsCollection, n.IsOwned))
            .Should().BeEquivalentTo([("Isbn", false, true), ("Shelf", false, false), ("Tags", true, false)]);
    }

    [Theory]
    [InlineData(typeof(Shelf), "Books", 2)]
    [InlineData(typeof(Book), "Tags", 1)]
    public async Task The_records_of_a_collection_can_be_queried(Type type, string navigation, int expected)
    {
        using var context = await CreateLibrary();

        var children = await AutoComputeExplorerHelper.Children(
            context, context.Model.FindEntityType(type)!.Name, "1", navigation, default);

        (await children!.ToListAsync()).Should().HaveCount(expected);
    }

    [Theory]
    [InlineData(typeof(Shelf), "Books", typeof(Book))]
    [InlineData(typeof(Book), "Tags", typeof(Tag))]
    public async Task A_query_can_be_restricted_to_the_records_of_a_collection(Type type, string navigation, Type target)
    {
        using var context = await CreateLibrary();
        context.Add(new Shelf { Name = "Prose", Books = [new Book { Tags = [new Tag()] }] });
        await context.SaveChangesAsync();
        var children = await AutoComputeExplorerHelper.Children(
            context, context.Model.FindEntityType(type)!.Name, "1", navigation, default);
        var entityType = context.Model.FindEntityType(target)!;
        var all = target == typeof(Book) ? (IQueryable<object>)context.Set<Book>() : context.Set<Tag>();

        var within = AutoComputeExplorerHelper.Within(entityType, all, children!);

        (await within.ToListAsync()).Should().BeEquivalentTo(await children!.ToListAsync());
    }

    [Theory]
    [InlineData("1", "Shelf")]
    [InlineData("1", "Nothing")]
    [InlineData("99", "Tags")]
    public async Task What_is_not_a_collection_of_a_record_is_not_found(string id, string navigation)
    {
        using var context = await CreateLibrary();

        var children = await AutoComputeExplorerHelper.Children(
            context, context.Model.FindEntityType(typeof(Book))!.Name, id, navigation, default);

        children.Should().BeNull();
    }

    private static async Task<EntDataModel> ModelOf(DbContext context, Type type, string id, HashSet<string>? include = null)
    {
        var entity = await AutoComputeExplorerHelper.FindAsync(context, context.Model.FindEntityType(type)!, id);
        return await AutoComputeExplorerHelper.EntityToModel(context, entity!, include, _ => true);
    }

    // A shelf with two books, the first of them with a tag
    private async Task<LibraryContext> CreateLibrary()
    {
        _connection.Open();
        var builder = new DbContextOptionsBuilder<LibraryContext>();
        builder.UseSqlite(_connection).UseAutoCompute();
        var context = new LibraryContext(builder.Options);
        await context.Database.EnsureCreatedAsync();
        context.Add(new Shelf { Name = "Poetry", Books = [new Book { Tags = [new Tag()] }, new Book()] });
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        return context;
    }

    public void Dispose() => _connection.Dispose();
}
