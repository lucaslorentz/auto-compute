using System.Linq.Expressions;

namespace LLL.AutoCompute.EFCore.Tests.Changes.Incremental;

public class ManyToManyDistinctTests : ManyToManyDistinctScenarios
{
    protected override Expression<Func<Person, IEnumerable<string>>> FriendsAndRelativesIds =>
        person => person.Friends
            .Concat(person.Relatives)
            .Distinct()
            .Select(p => p.Id)
            .ToArray();
}
