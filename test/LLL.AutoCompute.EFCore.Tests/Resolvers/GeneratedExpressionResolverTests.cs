using LLL.AutoCompute.Projectables.Internal;
using LLL.AutoCompute.ExpressiveSharp.Internal;
using AwesomeAssertions;
using EntityFrameworkCore.Projectables;
using ExpressiveSharp;
using LLL.AutoCompute.ExpressiveSharp;
using LLL.AutoCompute.Projectables;

namespace LLL.AutoCompute.EFCore.Tests.Resolvers;

public class ExpressiveCart
{
    public int Price { get; set; }

    [Expressive] public int Gross() => Price * 2;
    [Expressive] public int Total => Gross() + 1;
}

public class ProjectableCart
{
    public int Price { get; set; }

    [Projectable] public int Gross() => Price * 2;
    [Projectable] public int Total => Gross() + 1;
}

public class ExpressiveGiftCart : ExpressiveBaseCart
{
    [Expressive] public override int Fee() => 2;
    [Expressive] public override int Weight => 3;
}

public class ExpressiveBaseCart
{
    [Expressive] public virtual int Fee() => 1;
    [Expressive] public virtual int Weight => 1;
}

public class GeneratedExpressionResolverTests
{
    [Theory]
    [InlineData(typeof(ExpressiveCart))]
    [InlineData(typeof(ProjectableCart))]
    public void GivesTheBodyAsWritten_LeavingCallsToOtherMembers(Type type)
    {
        IExpressionResolver resolver = type == typeof(ExpressiveCart)
            ? new ExpressiveSharpExpressionResolver()
            : new ProjectablesExpressionResolver();

        var total = resolver.Resolve(type.GetProperty("Total")!, type)!;
        var gross = resolver.Resolve(type.GetMethod("Gross")!, type)!;

        // The generators name the parameter differently
        total.Body.ToString().Replace("@", "").Should().Be("(this.Gross() + 1)");
        gross.Body.ToString().Replace("@", "").Should().Be("(this.Price * 2)");
    }

    [Fact]
    public void ExpressiveSharp_GivesTheOverrideOfTheTypeTheMemberIsUsedOn()
    {
        var resolver = new ExpressiveSharpExpressionResolver();
        var fee = typeof(ExpressiveBaseCart).GetMethod("Fee")!;
        var weight = typeof(ExpressiveBaseCart).GetProperty("Weight")!;

        resolver.Resolve(fee, typeof(ExpressiveGiftCart))!.Body.ToString().Should().Be("2");
        resolver.Resolve(weight, typeof(ExpressiveGiftCart))!.Body.ToString().Should().Be("3");
        resolver.Resolve(fee, typeof(ExpressiveBaseCart))!.Body.ToString().Should().Be("1");
    }
}
