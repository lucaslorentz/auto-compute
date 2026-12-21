using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Computeds.AttributeDeclared;

/// <summary>[AutoCompute] with static expressions and hand-written resolvers: no generator package involved.</summary>
public class AutoComputeStaticTests
{
    [Fact]
    public async Task StaticFieldPropertyAndMethod_NeedNoResolver()
    {
        await using var context = await TestDb.CreateContext(b => b.Entity<AcStaticFlavours>());
        var entity = new AcStaticFlavours { Id = 1, Name = "abcd", N = 5 };
        context.Add(entity);
        await context.SaveChangesAsync();
        (entity.A, entity.B, entity.C).Should().Be((10, 6, 4));

        entity.N = 7;
        entity.Name = "ab";
        await context.SaveChangesAsync();
        (entity.A, entity.B, entity.C).Should().Be((14, 8, 2));
    }

    [Fact]
    public void InstanceMemberWithoutAResolver_FailsWithGuidance()
        => TestDb.GetModelError(b => b.Entity<AcNotExpressive>()).ToString()
            .Should().Contain("no expression resolver handles").And.Contain("AddExpressionResolver");

    [Fact]
    public void ResolverThatDeclinesEverything_FailsWithGuidance()
        => TestDb.GetModelError(b => b.Entity<AcNotExpressive>(), c => c.AddExpressionResolver(new FakeResolver())).ToString()
            .Should().Contain("no expression resolver handles");

    [Fact]
    public void ResolverReturningTheOpaqueCall_FailsSayingNothingGeneratedTheExpression()
        => TestDb.GetModelError(b => b.Entity<AcNotExpressive>(), c => c.AddExpressionResolver(new OpaqueResolver())).ToString()
            .Should().Contain("has no generated expression");

    [Fact]
    public async Task CustomResolver_SuppliesTheExpression()
    {
        await using var context = await TestDb.CreateContext(
            b => b.Entity<AcCustomResolved>(), c => c.AddExpressionResolver(new FakeResolver()));
        var entity = new AcCustomResolved { Id = 1, Seed = 2 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(42);

        entity.Seed = 10;
        await context.SaveChangesAsync();
        entity.V.Should().Be(50);
    }

    [Fact]
    public async Task MemberDeclaredByAnotherType_IsFoundThroughDeclaringType()
    {
        await using var context = await TestDb.CreateContext(b => b.Entity<AcOtherType>());
        var entity = new AcOtherType { Id = 1, N = 4 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(12);
    }

    [Fact]
    public void MemberMissingFromTheDeclaringType_FailsNamingThatType()
        => TestDb.GetModelError(b => b.Entity<AcOtherTypeMissing>()).ToString()
            .Should().Contain("no method, property or field named 'Missing' was found on 'AcOtherTypeCalcs'");

    [Fact]
    public async Task ResolverCanInterpretTheNameWithoutAnyMember()
    {
        await using var context = await TestDb.CreateContext(
            b => b.Entity<AcResolverOwnsLookup>(), c => c.AddExpressionResolver(new FakeResolver()));
        var entity = new AcResolverOwnsLookup { Id = 1, Seed = 2 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(42);
    }

    [Fact]
    public async Task FluentExpression_WinsOverTheAttribute()
    {
        await using var context = await TestDb.CreateContext(
            b => b.Entity<AcPrecedence>().Property(e => e.V).AutoCompute<AcPrecedence, int>(e => e.N * 10));
        var entity = new AcPrecedence { Id = 1, N = 4 };

        context.Add(entity);
        await context.SaveChangesAsync();

        entity.V.Should().Be(40);
    }

    [Fact]
    public async Task ExpressionModifiers_ApplyToAttributeDeclaredComputeds()
    {
        await using var context = await TestDb.CreateContext(
            b => b.Entity<AcModified>(),
            c => c.ConfigureAnalyzer((_, analyzer) => analyzer.AddExpressionModifier(expression =>
            {
                var lambda = (LambdaExpression)expression;
                return Expression.Lambda(Expression.Add(lambda.Body, Expression.Constant(100)), lambda.Parameters);
            })));
        var entity = new AcModified { Id = 1, N = 5 };
        context.Add(entity);
        await context.SaveChangesAsync();
        entity.V.Should().Be(105);

        entity.N = 7;
        await context.SaveChangesAsync();
        entity.V.Should().Be(107);
    }

    [Fact]
    public void MissingMember_ThrowsClearError()
        => TestDb.GetModelError(b => b.Entity<AcMissingMember>()).ToString()
            .Should().Contain("no method, property or field named 'DoesNotExist'");

    [Fact]
    public void StaticMemberOfWrongType_ThrowsClearError()
        => TestDb.GetModelError(b => b.Entity<AcWrongStaticType>()).ToString()
            .Should().Contain("returns Int64 but the property is Int32");
}
