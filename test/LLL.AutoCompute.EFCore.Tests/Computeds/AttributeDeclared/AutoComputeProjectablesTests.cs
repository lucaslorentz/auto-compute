using AwesomeAssertions;
using EntityFrameworkCore.Projectables;
using LLL.AutoCompute.EFCore.Internal;
using LLL.AutoCompute.Projectables;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests.Computeds.AttributeDeclared;

public class AcProjectableOrder
{
    public int Id { get; set; }
    public int Quantity { get; set; }
    public int Price { get; set; }

    [AutoCompute(FromMember = nameof(CalculateTotal))] public int Total { get; protected set; }

    // Projectables generates the expressions in another class, so members called from one must not be private
    [Projectable] public int CalculateTotal() => CalculateSubtotal() + 1;
    [Projectable] internal int CalculateSubtotal() => Quantity * Price;
}

public class AcProjectableProperty
{
    public int Id { get; set; }
    public string Name { get; set; } = "";

    [AutoCompute(FromMember = nameof(NameLength))] public int Length { get; protected set; }

    [Projectable] private int NameLength => Name.Length;
}

public class AcProjectableFluent
{
    public int Id { get; set; }
    public int N { get; set; }
    public int V { get; protected set; }

    [Projectable] public int CalculateDoubled() => N * 2;
}

public class AutoComputeProjectablesTests
{
    private static DbContextOptions Options<TContext>(SqliteConnection connection, bool projectables = true)
        where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        builder.UseSqlite(connection).EnableServiceProviderCaching(false).UseAutoCompute(c =>
        {
            if (projectables)
                c.AddProjectables();
        });
        return builder.Options;
    }

    private static async Task<SqliteConnection> Open()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        return connection;
    }

    [Fact]
    public async Task AddProjectables_AttributeCanPointToAProjectableMethod_ExpandingNestedMembers()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcProjectableOrder>(Options<AcSingleEntityContext<AcProjectableOrder>>(connection));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcProjectableOrder { Id = 1, Quantity = 2, Price = 3 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.Total.Should().Be(7);

        entity.Price = 10;
        await context.SaveChangesAsync();
        entity.Total.Should().Be(21);
    }

    [Fact]
    public async Task AddProjectables_AttributeCanPointToAProjectableProperty()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcProjectableProperty>(Options<AcSingleEntityContext<AcProjectableProperty>>(connection));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcProjectableProperty { Id = 1, Name = "abc" };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.Length.Should().Be(3);
    }

    [Fact]
    public async Task AddProjectables_ExpandsProjectableMembersInFluentExpressions()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcProjectableFluent>(
            Options<AcSingleEntityContext<AcProjectableFluent>>(connection),
            b => b.Entity<AcProjectableFluent>().ComputedProperty(e => e.V, e => e.CalculateDoubled()));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcProjectableFluent { Id = 1, N = 4 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(8);

        entity.N = 10;
        await context.SaveChangesAsync();
        entity.V.Should().Be(20);
    }

    [Fact]
    public async Task WithoutAddProjectables_AnAttributePointingToAProjectableMemberFails()
    {
        await using var connection = await Open();
        await using var context = new AcSingleEntityContext<AcProjectableOrder>(
            Options<AcSingleEntityContext<AcProjectableOrder>>(connection, projectables: false));

        var build = () => context.Model;

        build.Should().Throw<Exception>().Which.ToString().Should().Contain("no expression resolver handles");
    }

    [Fact]
    public void AddProjectables_KeepsTheBuilderTypeForChaining()
    {
        var builder = new DbContextOptionsBuilder<AcSingleEntityContext<AcProjectableFluent>>();
        builder.UseSqlite("Data Source=:memory:").UseAutoCompute(c => c.AddProjectables().EnableBackfillInMigrations());

        var extension = builder.Options.FindExtension<ComputedOptionsExtension>()!;
        extension.ExpressionResolvers.Should().ContainSingle().Which.Should().BeOfType<ProjectablesExpressionResolver>();
        extension.AnalyzerConfigurations.Should().ContainSingle();
        extension.EnableBackfillInMigrations.Should().BeTrue();
    }
}
