using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes.Incremental;

public class OneToManyFilteredCountTests : PersonTests
{
    private static readonly Expression<Func<Person, int>> _orangePetsCount =
        person => person.Pets.Where(p => p.Color == PetColor.Orange).Count();

    [Fact]
    public async Task TestCollectionElementAdded()
    {
        await UseNewContext(useLazyLoadingProxies: false);
        var person = Context.PersonA;
        var pet = new Cat { Id = "New", Color = PetColor.Orange };
        person.Pets.Add(pet);

        (await GetChanges(_orangePetsCount, c => c.NumberIncremental())).ShouldBe((person, 1));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementAddedInverse()
    {
        var person = Context.PersonA;
        var pet = new Cat { Id = "New", Color = PetColor.Orange, Owner = person };
        Context.Add(pet);

        (await GetChanges(_orangePetsCount, c => c.NumberIncremental())).ShouldBe((person, 1));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        await UseNewContext(useLazyLoadingProxies: false);
        var (person, pet) = (Context.PersonA, Context.PetA1);
        person.Pets.Remove(pet);

        (await GetChanges(_orangePetsCount, c => c.NumberIncremental())).ShouldBe((person, -1));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        var (person, pet) = (Context.PersonA, Context.PetA1);
        pet.Owner = null;

        (await GetChanges(_orangePetsCount, c => c.NumberIncremental())).ShouldBe((person, -1));
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementMoved()
    {
        var (personA, personB, pet) = (Context.PersonA, Context.PersonB, Context.PetA1);
        pet.Owner = personB;

        (await GetChanges(_orangePetsCount, c => c.NumberIncremental())).ShouldBe((personA, -1), (personB, 1));
        IsLoaded(personA, nameof(Person.Pets)).Should().BeFalse();
        IsLoaded(personB, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementModified()
    {
        var pet = Context.PetA1;
        pet.Color = PetColor.Other;

        (await GetChanges(_orangePetsCount, c => c.NumberIncremental())).ShouldBe((Context.PersonA, -1));
        IsLoaded(Context.PersonA, nameof(Person.Pets)).Should().BeFalse();
    }

    [Fact]
    public async Task DeltaTest()
    {
        await UseNewContext(useLazyLoadingProxies: false);
        var person = Context.PersonA;
        var newPet = new Cat { Id = "New", Color = PetColor.Orange };
        person.Pets.Add(newPet);
        var changesProvider = GetChangesProvider(_orangePetsCount, c => c.NumberIncremental());

        (await changesProvider.GetChangesAsync()).ShouldBe((person, 1));

        (await changesProvider.GetChangesAsync()).Should().BeEmpty();
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();

        await Load(person, nameof(Person.Pets));
        var pet = person.Pets.First(p => p != newPet);
        person.Pets.Clear();

        (await changesProvider.GetChangesAsync()).ShouldBe((person, -2));
    }
}
