using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests.Options;

public class ComplexPropertyTests
{
    public class Measure
    {
        public int A { get; set; }

        [AutoCompute(FromMember = "Zero")]
        public int B { get; set; }

        public static System.Linq.Expressions.Expression<Func<Measure, int>> Zero = m => m.A;
    }

    public class Sample
    {
        public int Id { get; set; }
        public Measure Value { get; set; } = new();
    }

    private class Context(DbContextOptions<Context> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<Sample>().ComplexProperty(s => s.Value);
    }

    [Fact]
    public void An_attribute_inside_a_complex_type_is_refused()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        var options = (DbContextOptions<Context>)new DbContextOptionsBuilder<Context>()
            .UseSqlite(connection).UseAutoCompute().Options;
        using var context = new Context(options);

        Action model = () => _ = context.Model;

        model.Should().Throw<InvalidOperationException>().WithMessage("*complex type*");
    }
}
