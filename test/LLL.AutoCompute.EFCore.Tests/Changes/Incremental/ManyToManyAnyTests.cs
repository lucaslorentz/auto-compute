using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes.Incremental;

public class ManyToManyAnyTests : PersonTests
{
    private static readonly Expression<Func<Person, bool>> _hasFriendsOrRelatives =
        person => person.Friends.Concat(person.Relatives).Any();

    [Fact]
    public async Task LoadsEntireCollectionsToDetermineAny()
    {
        var (personA, personB) = (Context.PersonA, Context.PersonB);
        await Load(personA, nameof(Person.RelativesInverse));
        personA.RelativesInverse.Add(personB);

        (await GetChanges(_hasFriendsOrRelatives, c => c.CurrentValueIncremental())).Should().HaveCount(1);
        IsLoaded(personB, nameof(Person.Friends)).Should().BeTrue();
        IsLoaded(personB, nameof(Person.Relatives)).Should().BeTrue();
    }
}
