using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes.Incremental;

/// <summary>The scenarios of a distinct union of two many-to-many collections, for each way of writing the expression.</summary>
public abstract class ManyToManyDistinctScenarios : PersonTests
{
    protected abstract Expression<Func<Person, IEnumerable<string>>> FriendsAndRelativesIds { get; }

    [Fact]
    public async Task TestCollectionElementAdded()
    {
        var (personA, personB) = (Context.PersonA, Context.PersonB);
        await Load(personB, nameof(Person.Relatives));
        personB.Relatives.Add(personA);

        (await GetChanges(FriendsAndRelativesIds, c => c.SetIncremental())).Should().BeEmpty();
        IsLoaded(personB, nameof(Person.Friends)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        await UseNewContext(seedData: MakePersonAAlsoARelativeOfPersonB);
        var personB = Context.PersonB;
        await Load(personB, nameof(Person.Friends));
        personB.Friends.Clear();

        (await GetChanges(FriendsAndRelativesIds, c => c.SetIncremental())).Should().BeEmpty();
        IsLoaded(personB, nameof(Person.Relatives)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        await UseNewContext(seedData: MakePersonAAlsoARelativeOfPersonB);
        var personA = Context.PersonA;
        await Load(personA, nameof(Person.FriendsInverse));
        personA.FriendsInverse.Clear();

        (await GetChanges(FriendsAndRelativesIds, c => c.SetIncremental())).Should().BeEmpty();
        IsLoaded(Context.PersonB, nameof(Person.Relatives)).Should().BeFalse();
    }

    // PersonA is already a friend of PersonB, so the union has it from both collections.
    private static Task MakePersonAAlsoARelativeOfPersonB(PersonDbContext context)
    {
        context.PersonB.Relatives.Add(context.PersonA);
        return Task.CompletedTask;
    }
}
