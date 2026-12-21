using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class FilteredCollectionTests : PersonTests
{
    private static readonly Expression<Func<Person, int>> _orangePetsCount =
        person => person.Pets.Where(p => p.Color == PetColor.Orange).Count();

    [Fact]
    public async Task TestCollectionElementAdded()
    {
        var person = Context.PersonA;
        person.Pets.Add(new Cat { Id = "New", Color = PetColor.Orange });

        (await GetChanges(_orangePetsCount, c => c.ValueChange())).ShouldBe((person, new(1, 2)));
    }

    [Fact]
    public async Task TestCollectionElementAddedInverse()
    {
        var person = Context.PersonA;
        Context.Add(new Cat { Id = "New", Color = PetColor.Orange, Owner = person });

        (await GetChanges(_orangePetsCount, c => c.ValueChange())).ShouldBe((person, new(1, 2)));
    }

    [Fact]
    public async Task TestCollectionElementModified()
    {
        Context.PetA1.Color = PetColor.Other;

        (await GetChanges(_orangePetsCount, c => c.ValueChange())).ShouldBe((Context.PersonA, new(1, 0)));
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        var person = Context.PersonA;
        person.Pets.Remove(Context.PetA1);

        (await GetChanges(_orangePetsCount, c => c.ValueChange())).ShouldBe((person, new(1, 0)));
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        var person = Context.PersonA;
        Context.PetA1.Owner = null;

        (await GetChanges(_orangePetsCount, c => c.ValueChange())).ShouldBe((person, new(1, 0)));
    }

    [Fact]
    public async Task DeltaChangesTest()
    {
        var person = Context.PersonA;
        var changesProvider = GetChangesProvider(_orangePetsCount, c => c.ValueChange());

        // Add a cat
        person.Pets.Add(new Cat { Id = "New", Color = PetColor.Orange });
        (await changesProvider.GetChangesAsync()).ShouldBe((person, new(1, 2)));

        // No other change
        (await changesProvider.GetChangesAsync()).Should().BeEmpty();

        // Remove a cat
        person.Pets.RemoveAt(0);
        (await changesProvider.GetChangesAsync()).ShouldBe((person, new(2, 1)));
    }
}
