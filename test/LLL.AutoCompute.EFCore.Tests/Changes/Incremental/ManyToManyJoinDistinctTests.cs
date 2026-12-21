using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes.Incremental;

public class ManyToManyJoinDistinctTests : ManyToManyDistinctScenarios
{
    protected override Expression<Func<Person, IEnumerable<string>>> ComputedExpression { get; } =
        (Person person) => person.FriendsJoin.Select(f => f.ToPerson)
            .Concat(person.RelativesJoin.Select(x => x.ToPerson))
            .Distinct()
            .Select(p => p.Id)
            .ToArray();
}
