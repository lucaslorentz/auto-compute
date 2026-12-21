using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes.Incremental;

public class OneToManyFilteredItemsTests : PersonTests
{
    private static readonly Expression<Func<Person, IEnumerable<Pet>>> _orangePets =
        person => person.Pets.Where(p => p.Color == PetColor.Orange);

    [Fact]
    public async Task TestCollectionElementAdded()
    {
        await UseNewContext(useLazyLoadingProxies: false);
        var person = Context.PersonA;
        var pet = new Cat { Id = "New", Color = PetColor.Orange };
        person.Pets.Add(pet);

        (await GetChanges(_orangePets, c => c.SetIncremental())).ShouldBe((person, new() { Removed = [], Added = [pet] }));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementAddedInverse()
    {
        var person = Context.PersonA;
        var pet = new Cat { Id = "New", Color = PetColor.Orange, Owner = person };
        Context.Add(pet);

        (await GetChanges(_orangePets, c => c.SetIncremental())).ShouldBe((person, new() { Removed = [], Added = [pet] }));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        await UseNewContext(useLazyLoadingProxies: false);
        var (person, pet) = (Context.PersonA, Context.PetA1);
        person.Pets.Remove(pet);

        (await GetChanges(_orangePets, c => c.SetIncremental())).ShouldBe((person, new() { Removed = [pet], Added = [] }));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        var (person, pet) = (Context.PersonA, Context.PetA1);
        pet.Owner = null;

        (await GetChanges(_orangePets, c => c.SetIncremental())).ShouldBe((person, new() { Removed = [pet], Added = [] }));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementMoved()
    {
        var (personA, personB, pet) = (Context.PersonA, Context.PersonB, Context.PetA1);
        pet.Owner = personB;

        (await GetChanges(_orangePets, c => c.SetIncremental())).ShouldBe(
            (personA, new() { Removed = [pet], Added = [] }),
            (personB, new() { Removed = [], Added = [pet] }));
        IsLoaded(personA, nameof(Person.Pets)).Should().BeFalse();
        IsLoaded(personB, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementModified()
    {
        var pet = Context.PetA1;
        pet.Color = PetColor.Other;

        (await GetChanges(_orangePets, c => c.SetIncremental())).ShouldBe((Context.PersonA, new() { Removed = [pet], Added = [] }));
        IsLoaded(Context.PersonA, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task DeltaTest()
    {
        await UseNewContext(useLazyLoadingProxies: false);
        var person = Context.PersonA;
        var newPet = new Cat { Id = "New", Color = PetColor.Orange };
        person.Pets.Add(newPet);
        var changesProvider = GetChangesProvider(_orangePets, c => c.SetIncremental());

        (await changesProvider.GetChangesAsync()).ShouldBe((person, new() { Removed = [], Added = [newPet] }));

        (await changesProvider.GetChangesAsync()).Should().BeEmpty();
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();

        await Load(person, nameof(Person.Pets));
        var pet = person.Pets.First(p => p != newPet);
        person.Pets.Clear();

        (await changesProvider.GetChangesAsync()).ShouldBe((person, new() { Removed = [pet, newPet], Added = [] }));
    }
}
