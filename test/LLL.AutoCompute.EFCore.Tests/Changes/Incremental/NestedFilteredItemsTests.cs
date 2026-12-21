using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes.Incremental;

public class NestedFilteredItemsTests : PersonTests
{
    private static readonly Expression<Func<Person, IEnumerable<Pet>>> _friendsOrangePets =
        person => person.Friends.SelectMany(f => f.Pets).Where(p => p.Color == PetColor.Orange);

    [Fact]
    public async Task TestNestedCollectionElementModified()
    {
        Context.PetA1.Color = PetColor.Other;

        (await GetChanges(_friendsOrangePets, c => c.SetIncremental())).ShouldBe(
            (Context.PersonB, new() { Removed = [Context.PetA1], Added = [] }));
        IsLoaded(Context.PersonB, nameof(Person.Friends)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        var personB = Context.PersonB;
        await Load(personB, nameof(Person.Friends));
        personB.Friends.Clear();

        (await GetChanges(_friendsOrangePets, c => c.SetIncremental())).ShouldBe(
            (personB, new() { Removed = [Context.PetA1], Added = [] }));
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        var personA = Context.PersonA;
        await Load(personA, nameof(Person.FriendsInverse));
        personA.FriendsInverse.Clear();

        (await GetChanges(_friendsOrangePets, c => c.SetIncremental())).ShouldBe(
            (Context.PersonB, new() { Removed = [Context.PetA1], Added = [] }));
        IsLoaded(Context.PersonB, nameof(Person.Friends)).Should().BeFalse();
    }
}
