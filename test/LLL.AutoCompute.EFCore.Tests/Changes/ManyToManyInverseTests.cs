using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class ManyToManyInverseTests : PersonTests
{
    private static readonly Expression<Func<Person, int>> _friendsInverseCount =
        person => person.FriendsInverse.Count;

    [Fact]
    public async Task TestCollectionElementAdded()
    {
        var personB = Context.PersonB;
        await Load(personB, nameof(Person.Friends));
        var newPerson = new Person { Id = "New" };
        personB.Friends.Add(newPerson);

        (await GetChanges(_friendsInverseCount, c => c.ValueChange())).ShouldBe((newPerson, new(0, 1)));
    }

    [Fact]
    public async Task TestCollectionElementAddedInverse()
    {
        var personB = Context.PersonB;
        var newPerson = new Person { Id = "New", FriendsInverse = { personB } };
        Context.Add(newPerson);

        (await GetChanges(_friendsInverseCount, c => c.ValueChange())).ShouldBe((newPerson, new(0, 1)));
    }

    [Fact]
    public async Task TestCollectionElementModified()
    {
        Context.PersonA.FirstName = "Modified";

        (await GetChanges(_friendsInverseCount, c => c.ValueChange())).Should().BeEmpty();
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        var personB = Context.PersonB;
        await Load(personB, nameof(Person.Friends));
        personB.Friends.RemoveAt(0);

        (await GetChanges(_friendsInverseCount, c => c.ValueChange())).ShouldBe((Context.PersonA, new(1, 0)));
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        var personA = Context.PersonA;
        await Load(personA, nameof(Person.FriendsInverse));
        personA.FriendsInverse.RemoveAt(0);

        (await GetChanges(_friendsInverseCount, c => c.ValueChange())).ShouldBe((Context.PersonA, new(1, 0)));
    }
}
