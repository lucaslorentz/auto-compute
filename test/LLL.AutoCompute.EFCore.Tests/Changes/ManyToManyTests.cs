using System.Linq.Expressions;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class ManyToManyTests : PersonTests
{
    private static readonly Expression<Func<Person, int>> _friendsCount =
        person => person.Friends.Count;

    [Fact]
    public async Task TestCollectionElementAdded()
    {
        var personB = Context.PersonB;
        await Load(personB, nameof(Person.Friends));
        var newPerson = new Person { Id = "New" };
        personB.Friends.Add(newPerson);

        (await GetChanges(_friendsCount, c => c.ValueChange())).ShouldBe((personB, new(1, 2)));
    }

    [Fact]
    public async Task TestCollectionElementAddedInverse()
    {
        var personB = Context.PersonB;
        var newPerson = new Person { Id = "New", FriendsInverse = { personB } };
        Context.Add(newPerson);

        (await GetChanges(_friendsCount, c => c.ValueChange())).ShouldBe((personB, new(1, 2)));
    }

    [Fact]
    public async Task TestCollectionElementModified()
    {
        Context.PersonA.FirstName = "Modified";

        (await GetChanges(_friendsCount, c => c.ValueChange())).Should().BeEmpty();
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        var personB = Context.PersonB;
        await Load(personB, nameof(Person.Friends));
        personB.Friends.RemoveAt(0);

        (await GetChanges(_friendsCount, c => c.ValueChange())).ShouldBe((Context.PersonB, new(1, 0)));
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        var personA = Context.PersonA;
        await Load(personA, nameof(Person.FriendsInverse));
        personA.FriendsInverse.RemoveAt(0);

        (await GetChanges(_friendsCount, c => c.ValueChange())).ShouldBe((Context.PersonB, new(1, 0)));
    }

    [Fact]
    public async Task TestJoinEntryRemovedDirectly()
    {
        await UseNewContext(useLazyLoadingProxies: false);
        // Only the join entity is loaded, not the people it connects
        Context.Remove(await Context.Set<FriendsJoin>().SingleAsync());

        (await GetChanges(_friendsCount, c => c.ValueChange())).ShouldBe((Context.PersonB, new(1, 0)));
    }
}
