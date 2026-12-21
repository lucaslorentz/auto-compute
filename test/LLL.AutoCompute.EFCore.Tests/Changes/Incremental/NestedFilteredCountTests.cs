using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes.Incremental;

public class NestedFilteredCountTests : PersonTests
{
    private static readonly Expression<Func<Person, int>> _friendsOrangePetsCount =
        person => person.Friends.SelectMany(f => f.Pets).Where(p => p.Color == PetColor.Orange).Count();

    [Fact]
    public async Task TestNestedCollectionElementModified()
    {
        Context.PetA1.Color = PetColor.Other;

        (await GetChanges(_friendsOrangePetsCount, c => c.NumberIncremental())).ShouldBe((Context.PersonB, -1));
        IsLoaded(Context.PersonB, nameof(Person.Friends)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        var personB = Context.PersonB;
        await Load(personB, nameof(Person.Friends));
        personB.Friends.Clear();

        (await GetChanges(_friendsOrangePetsCount, c => c.NumberIncremental())).ShouldBe((personB, -1));
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        var personA = Context.PersonA;
        await Load(personA, nameof(Person.FriendsInverse));
        personA.FriendsInverse.Clear();

        (await GetChanges(_friendsOrangePetsCount, c => c.NumberIncremental())).ShouldBe((Context.PersonB, -1));
        IsLoaded(Context.PersonB, nameof(Person.Friends)).Should().BeFalse();
    }
}
