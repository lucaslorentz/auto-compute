using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class CollectionTests : PersonTests
{
    private static readonly Expression<Func<Person, int>> _petsCount =
        person => person.Pets.Count;

    [Fact]
    public async Task TestCollectionElementAdded()
    {
        var person = Context.PersonA;
        person.Pets.Add(new Cat { Id = "New", Color = PetColor.Orange });

        (await GetChanges(_petsCount, c => c.ValueChange())).ShouldBe((person, new(1, 2)));
    }

    [Fact]
    public async Task TestCollectionElementAddedInverse()
    {
        var person = Context.PersonA;
        Context.Add(new Cat { Id = "New", Color = PetColor.Orange, Owner = person });

        (await GetChanges(_petsCount, c => c.ValueChange())).ShouldBe((person, new(1, 2)));
    }

    [Fact]
    public async Task TestCollectionElementModified()
    {
        Context.PetA1.Color = PetColor.Other;

        (await GetChanges(_petsCount, c => c.ValueChange())).Should().BeEmpty();
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        var person = Context.PersonA;
        person.Pets.Remove(Context.PetA1);

        (await GetChanges(_petsCount, c => c.ValueChange())).ShouldBe((person, new(1, 0)));
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        var person = Context.PersonA;
        Context.PetA1.Owner = null;

        (await GetChanges(_petsCount, c => c.ValueChange())).ShouldBe((person, new(1, 0)));
    }
}
