using LLL.AutoCompute.Projectables.Internal;
using AwesomeAssertions;
using EntityFrameworkCore.Projectables;
using LLL.AutoCompute.EFCore.Internal;
using LLL.AutoCompute.Projectables;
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
    [Fact]
    public async Task AddProjectables_AttributeCanPointToAProjectableMethod_ExpandingNestedMembers()
    {
        await using var context = await TestDb.CreateContext(b => b.Entity<AcProjectableOrder>(), c => c.AddProjectables());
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
        await using var context = await TestDb.CreateContext(b => b.Entity<AcProjectableProperty>(), c => c.AddProjectables());
        var entity = new AcProjectableProperty { Id = 1, Name = "abc" };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.Length.Should().Be(3);
    }

    [Fact]
    public async Task AddProjectables_ExpandsProjectableMembersInFluentExpressions()
    {
        await using var context = await TestDb.CreateContext(
            b => b.Entity<AcProjectableFluent>().ComputedProperty(e => e.V, e => e.CalculateDoubled()), c => c.AddProjectables());
        var entity = new AcProjectableFluent { Id = 1, N = 4 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(8);

        entity.N = 10;
        await context.SaveChangesAsync();
        entity.V.Should().Be(20);
    }

    [Fact]
    public void WithoutAddProjectables_AnAttributePointingToAProjectableMemberFails()
        => TestDb.GetModelError(b => b.Entity<AcProjectableOrder>()).ToString()
            .Should().Contain("no expression resolver handles");

    [Fact]
    public void AddProjectables_KeepsTheBuilderTypeForChaining()
    {
        var builder = new DbContextOptionsBuilder();
        builder.UseSqlite("Data Source=:memory:").UseAutoCompute(c => c.AddProjectables().EnableBackfillInMigrations());

        var extension = builder.Options.FindExtension<ComputedOptionsExtension>()!;
        extension.ExpressionResolvers.Should().ContainSingle().Which.Should().BeOfType<ProjectablesExpressionResolver>();
        extension.AnalyzerConfigurations.Should().ContainSingle();
        extension.EnableBackfillInMigrations.Should().BeTrue();
    }
}
