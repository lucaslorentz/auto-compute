using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class ManyToManyWithoutJoinNavigationsTests : PersonTests
{
    private static readonly Expression<Func<Person, int>> _colleaguesCount =
        person => person.Colleagues.Count;

    [Fact]
    public async Task TestCollectionElementAdded()
    {
        var personB = Context.PersonB;
        await Load(personB, nameof(Person.Colleagues));
        var newPerson = new Person { Id = "New" };
        personB.Colleagues.Add(newPerson);

        (await GetChanges(_colleaguesCount, c => c.ValueChange())).ShouldBe((personB, new(1, 2)));
    }

    [Fact]
    public async Task TestCollectionElementAddedInverse()
    {
        var personB = Context.PersonB;
        var newPerson = new Person { Id = "New", ColleaguesInverse = { personB } };
        Context.Add(newPerson);

        (await GetChanges(_colleaguesCount, c => c.ValueChange())).ShouldBe((personB, new(1, 2)));
    }

    [Fact]
    public async Task TestCollectionElementModified()
    {
        Context.PersonA.FirstName = "Modified";

        (await GetChanges(_colleaguesCount, c => c.ValueChange())).Should().BeEmpty();
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        var personB = Context.PersonB;
        await Load(personB, nameof(Person.Colleagues));
        personB.Colleagues.RemoveAt(0);

        (await GetChanges(_colleaguesCount, c => c.ValueChange())).ShouldBe((Context.PersonB, new(1, 0)));
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        var personA = Context.PersonA;
        await Load(personA, nameof(Person.ColleaguesInverse));
        personA.ColleaguesInverse.RemoveAt(0);

        (await GetChanges(_colleaguesCount, c => c.ValueChange())).ShouldBe((Context.PersonB, new(1, 0)));
    }

    [Fact]
    public async Task TestJoinEntryAddedDirectly()
    {
        var (personA, personB) = (Context.PersonA, Context.PersonB);
        AddColleaguesJoin(personA.Id, personB.Id);

        (await GetChanges(_colleaguesCount, c => c.ValueChange())).ShouldBe((personA, new(0, 1)));
    }

    [Fact]
    public async Task TestJoinEntryAddedDirectlyWithUntrackedPrincipals()
    {
        AddColleaguesJoin(PersonDbContext.PersonAId, PersonDbContext.PersonBId);

        (await GetChanges(_colleaguesCount, c => c.ValueChange())).ShouldBe((Context.PersonA, new(0, 1)));
    }

    private void AddColleaguesJoin(string fromPersonId, string toPersonId)
        => Context.Set<Dictionary<string, object>>("ColleaguesJoin").Add(new Dictionary<string, object>
        {
            ["FromPersonId"] = fromPersonId,
            ["ToPersonId"] = toPersonId,
        });
}
