using System.Linq.Expressions;
using System.Reflection;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Resolvers;

public class StaticMemberExpressionResolverTests
{
    private class Sample
    {
        public int N { get; set; } = 3;

        public static readonly Expression<Func<Sample, int>> Field = s => s.N * 2;
        public static Expression<Func<Sample, int>> Property => s => s.N + 1;
        public static Expression<Func<Sample, int>> Method() => s => s.N - 1;

        public static readonly Expression<Func<Sample, int>>? NotInitialized = null;
        public static int NotAnExpression => 7;

        public int InstanceMethod() => N;
        public int InstanceProperty => N;
    }

    private static LambdaExpression? Resolve(string name, Type? declaringType = null)
        => StaticMemberExpressionResolver.Instance.Resolve(
            new ExpressionResolverContext(typeof(Sample), typeof(Sample).GetProperty(nameof(Sample.N))!, name, declaringType));

    [Theory]
    [InlineData(nameof(Sample.Field), 6)]
    [InlineData(nameof(Sample.Property), 4)]
    [InlineData(nameof(Sample.Method), 2)]
    public void ResolvesStaticFieldPropertyAndMethod(string name, int expected)
    {
        var lambda = Resolve(name);

        lambda.Should().NotBeNull();
        lambda!.Parameters.Should().ContainSingle().Which.Type.Should().Be<Sample>();
        lambda.Compile().DynamicInvoke(new Sample()).Should().Be(expected);
    }

    [Theory]
    [InlineData(nameof(Sample.InstanceMethod))]
    [InlineData(nameof(Sample.InstanceProperty))]
    public void InstanceMembers_AreLeftToOtherResolvers(string name)
        => Resolve(name).Should().BeNull();

    [Fact]
    public void StaticMemberThatIsNotAnExpression_Throws()
    {
        var resolve = () => Resolve(nameof(Sample.NotAnExpression));
        resolve.Should().Throw<InvalidOperationException>().WithMessage("*must be an Expression<Func<Sample, ...>>*");
    }

    [Fact]
    public void StaticMemberThatReturnsNull_Throws()
    {
        var resolve = () => Resolve(nameof(Sample.NotInitialized));
        resolve.Should().Throw<InvalidOperationException>().WithMessage("*returned null*static initialization*");
    }

    [Fact]
    public void MemberCanBeDeclaredByAnotherType()
    {
        var lambda = Resolve(nameof(Calcs.Doubled), typeof(Calcs));

        lambda.Should().NotBeNull();
        lambda!.Compile().DynamicInvoke(new Sample()).Should().Be(6);
    }

    [Fact]
    public void UnknownMember_IsLeftToOtherResolvers()
        => Resolve("Missing").Should().BeNull();

    [Fact]
    public void FindMember_ExplainsWhyNothingWasFound()
    {
        var context = new ExpressionResolverContext(typeof(Sample), typeof(Sample).GetProperty(nameof(Sample.N))!, "Missing");

        context.TryFindMember().Should().BeNull();
        var find = () => context.FindMember();
        find.Should().Throw<InvalidOperationException>().WithMessage("*no method, property or field named 'Missing' was found on 'Sample'*");
    }

    private static class Calcs
    {
        public static readonly Expression<Func<Sample, int>> Doubled = s => s.N * 2;
    }
}
