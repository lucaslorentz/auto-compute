using LLL.AutoCompute.EFCore.Explorer.Internal;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Explorer.Tests;

public class FindRecordTests
{
    private class Document
    {
        public Guid Id { get; set; }
    }

    private class DocumentContext(DbContextOptions<DocumentContext> options) : DbContext(options)
    {
        public DbSet<Document> Documents => Set<Document>();
    }

    [Fact]
    public async Task A_record_with_a_Guid_key_is_found_by_its_id()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        using var context = new DocumentContext(new DbContextOptionsBuilder<DocumentContext>().UseSqlite(connection).Options);
        context.Database.EnsureCreated();
        var document = new Document { Id = Guid.NewGuid() };
        context.Add(document);
        await context.SaveChangesAsync();

        var found = await AutoComputeExplorerHelper.FindAsync(
            context, context.Model.FindEntityType(typeof(Document))!, document.Id.ToString());

        found.Should().BeSameAs(document);
    }
}
