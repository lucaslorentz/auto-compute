using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes.Incremental;

public class OneToManyConcatFilteredCountTests : PersonTests
{
    private static readonly Expression<Func<Person, int>> _orangeAndBlackPetsCount =
        person => person.Pets.Where(p => p.Color == PetColor.Orange)
            .Concat(person.Pets.Where(p => p.Color == PetColor.Black))
            .Count();

    [Fact]
    public async Task TestCollectionElementAdded()
    {
        await UseNewContext(useLazyLoadingProxies: false);
        var person = Context.PersonA;
        var pet = new Cat { Id = "New", Color = PetColor.Orange };
        person.Pets.Add(pet);

        (await GetChanges(_orangeAndBlackPetsCount, c => c.NumberIncremental())).ShouldBe((person, 1));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementAddedInverse()
    {
        var person = Context.PersonA;
        var pet = new Cat { Id = "New", Color = PetColor.Orange, Owner = person };
        Context.Add(pet);

        (await GetChanges(_orangeAndBlackPetsCount, c => c.NumberIncremental())).ShouldBe((person, 1));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        await UseNewContext(useLazyLoadingProxies: false);
        var (person, pet) = (Context.PersonA, Context.PetA1);
        person.Pets.Remove(pet);

        (await GetChanges(_orangeAndBlackPetsCount, c => c.NumberIncremental())).ShouldBe((person, -1));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        var (person, pet) = (Context.PersonA, Context.PetA1);
        pet.Owner = null;

        (await GetChanges(_orangeAndBlackPetsCount, c => c.NumberIncremental())).ShouldBe((person, -1));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementModifiedToBeFilteredOut()
    {
        var pet = Context.PetA1;
        pet.Color = PetColor.Other;

        (await GetChanges(_orangeAndBlackPetsCount, c => c.NumberIncremental())).ShouldBe((Context.PersonA, -1));
        IsLoaded(Context.PersonA, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementModifiedToContinue()
    {
        var pet = Context.PetA1;
        pet.Color = PetColor.Black;

        (await GetChanges(_orangeAndBlackPetsCount, c => c.NumberIncremental())).Should().BeEmpty();
        IsLoaded(Context.PersonA, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task DeltaTest()
    {
        await UseNewContext(useLazyLoadingProxies: false);
        var person = Context.PersonA;
        person.Pets.Add(new Cat { Id = "New", Color = PetColor.Orange });
        var changesProvider = GetChangesProvider(_orangeAndBlackPetsCount, c => c.NumberIncremental());

        (await changesProvider.GetChangesAsync()).ShouldBe((person, 1));

        (await changesProvider.GetChangesAsync()).Should().BeEmpty();

        person.Pets.Clear();
        (await changesProvider.GetChangesAsync()).ShouldBe((person, -1));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }
}
