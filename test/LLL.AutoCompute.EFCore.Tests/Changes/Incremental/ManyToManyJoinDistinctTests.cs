using System.Linq.Expressions;

namespace LLL.AutoCompute.EFCore.Tests.Changes.Incremental;

public class ManyToManyJoinDistinctTests : ManyToManyDistinctScenarios
{
    protected override Expression<Func<Person, IEnumerable<string>>> FriendsAndRelativesIds =>
        person => person.FriendsJoin.Select(f => f.ToPerson)
            .Concat(person.RelativesJoin.Select(x => x.ToPerson))
            .Distinct()
            .Select(p => p.Id)
            .ToArray();
}
