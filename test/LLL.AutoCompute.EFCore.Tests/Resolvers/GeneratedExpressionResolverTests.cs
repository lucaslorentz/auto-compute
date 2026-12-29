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
}
