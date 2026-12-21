using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes.Incremental;

public class ManyToManyDistinctTests : ManyToManyDistinctScenarios
{
    protected override Expression<Func<Person, IEnumerable<string>>> ComputedExpression { get; } =
        (Person person) => person.Friends
            .Concat(person.Relatives)
            .Distinct()
            .Select(p => p.Id)
            .ToArray();
}
