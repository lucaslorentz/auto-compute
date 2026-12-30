using LLL.AutoCompute.ExpressiveSharp.Internal;
using AwesomeAssertions;
using ExpressiveSharp;
using LLL.AutoCompute.EFCore.Internal;
using LLL.AutoCompute.ExpressiveSharp;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests.Computeds.AttributeDeclared;

public class AcFluentExpressive
{
    public int Id { get; set; }
    public int N { get; set; }
    public int V { get; protected set; }

    [Expressive] public int CalculateDoubled() => N * 2;
}

public class AutoComputeExpressiveSharpTests
{
    [Fact]
    public async Task ExpressiveResolver_ExpandsNestedMembersRecursively()
    {
        await using var context = await TestDb.CreateContext(
            b => b.Entity<AcNestedExpressive>(), c => c.AddExpressiveSharp());
        var entity = new AcNestedExpressive { Id = 1, N = 1 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(24);    // ((1 + 10) + 1) * 2

        entity.N = 5;
        await context.SaveChangesAsync();
        entity.V.Should().Be(32);    // ((5 + 10) + 1) * 2
    }

    [Fact]
    public void AddExpressiveSharp_KeepsTheBuilderTypeForChaining()
    {
        var builder = new DbContextOptionsBuilder();
        builder.UseSqlite("Data Source=:memory:").UseAutoCompute(c => c.AddExpressiveSharp().EnableBackfillInMigrations());

        var extension = builder.Options.FindExtension<ComputedOptionsExtension>()!;
        extension.ExpressionResolvers.Should().ContainSingle().Which.Should().BeOfType<ExpressiveSharpExpressionResolver>();
        extension.AnalyzerConfigurations.Should().ContainSingle();
        extension.EnableBackfillInMigrations.Should().BeTrue();
    }

    [Fact]
    public async Task AddExpressiveSharp_AttributeCanPointToAnExpressiveMember()
    {
        await using var context = await TestDb.CreateContext(b => b.Entity<AcNestedExpressive>(), c => c.AddExpressiveSharp());
        var entity = new AcNestedExpressive { Id = 1, N = 1 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(24);

        entity.N = 5;
        await context.SaveChangesAsync();
        entity.V.Should().Be(32);
    }

    [Fact]
    public async Task AddExpressiveSharp_ExpandsExpressiveMembersInFluentExpressions()
    {
        await using var context = await TestDb.CreateContext(
            b => b.Entity<AcFluentExpressive>().ComputedProperty(e => e.V, e => e.CalculateDoubled()), c => c.AddExpressiveSharp());
        var entity = new AcFluentExpressive { Id = 1, N = 4 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(8);

        entity.N = 10;
        await context.SaveChangesAsync();
        entity.V.Should().Be(20);
    }

    [Fact]
    public void WithoutAddExpressiveSharp_AFluentExpressionCallingAnExpressiveMemberIsOpaque()
        => TestDb.GetModelError(b => b.Entity<AcFluentExpressive>().ComputedProperty(e => e.V, e => e.CalculateDoubled())).ToString()
            .Should().Contain("doesn't have observed members");

    [Fact]
    public void ContextsWithAndWithoutAddExpressiveSharp_DoNotShareTheServiceProviderOrTheModel()
        => ShouldNotShareTheModelWithAContextWithoutResolvers(c => c.AddExpressiveSharp());

    [Fact]
    public void ContextsWithDifferentResolvers_DoNotShareTheServiceProviderOrTheModel()
        => ShouldNotShareTheModelWithAContextWithoutResolvers(c => c.AddExpressionResolver(new ExpressiveSharpExpressionResolver()));

    // Same context type, service provider caching ON (the default): the first model must not leak to the second.
    private static void ShouldNotShareTheModelWithAContextWithoutResolvers(Action<ComputedOptionsBuilder> resolver)
    {
        TestDb.BuildModel(b => b.Entity<AcOverloaded>(), resolver, serviceProviderCaching: true)
            .GetEntityTypes().Should().NotBeEmpty();

        TestDb.GetModelError(b => b.Entity<AcOverloaded>(), serviceProviderCaching: true).ToString()
            .Should().Contain("no expression resolver handles");
    }
}
