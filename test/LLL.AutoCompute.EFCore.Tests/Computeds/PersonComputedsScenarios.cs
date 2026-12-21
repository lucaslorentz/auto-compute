using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Computeds;

/// <summary>What saving does to the computeds over a person's pets, for each way of calculating them.</summary>
public abstract class PersonComputedsScenarios(PersonDbContextParams parameters, bool useLazyLoadingProxies, bool loadsPets)
    : PersonTests(parameters, useLazyLoadingProxies)
{
    [Fact]
    public async Task TestCollectionElementAdded()
    {
        var person = GetPersonAWithInitialComputeds();
        person.Pets.Add(new Cat { Id = "New", Color = PetColor.Orange });
        await Context.SaveChangesAsync();

        ShouldHavePets(person, orange: 2, black: 0);
        IsLoaded(person, nameof(Person.Pets)).Should().Be(loadsPets);
    }

    [Fact]
    public async Task TestCollectionElementAddedInverse()
    {
        var person = GetPersonAWithInitialComputeds();
        Context.Add(new Cat { Id = "New", Color = PetColor.Orange, Owner = person });
        await Context.SaveChangesAsync();

        ShouldHavePets(person, orange: 2, black: 0);
        IsLoaded(person, nameof(Person.Pets)).Should().Be(loadsPets);
    }

    [Fact]
    public async Task TestCollectionElementModified()
    {
        var person = GetPersonAWithInitialComputeds();
        Context.PetA1.Color = PetColor.Black;
        await Context.SaveChangesAsync();

        ShouldHavePets(person, orange: 0, black: 1);
        IsLoaded(person, nameof(Person.Pets)).Should().Be(loadsPets);
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        var person = GetPersonAWithInitialComputeds();
        var pet = Context.PetA1;
        person.Pets.Remove(pet);
        await Context.SaveChangesAsync();

        ShouldHavePets(person, orange: 0, black: 0);
        IsLoaded(person, nameof(Person.Pets)).Should().Be(loadsPets);
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        var person = GetPersonAWithInitialComputeds();
        Context.PetA1.Owner = null;
        await Context.SaveChangesAsync();

        ShouldHavePets(person, orange: 0, black: 0);
        IsLoaded(person, nameof(Person.Pets)).Should().Be(loadsPets);
    }

    protected Person GetPersonAWithInitialComputeds()
    {
        var person = Context.PersonA;
        person.FullName.Should().Be("John Doe");
        ShouldHavePets(person, orange: 1, black: 0);
        return person;
    }

    /// <summary>Asserts every computed over the pets, for a person whose pets are all orange or black.</summary>
    private static void ShouldHavePets(Person person, int orange, int black)
    {
        person.NumberOfOrangePets.Should().Be(orange);
        person.HasOrangePets.Should().Be(orange > 0);
        person.NumberOfBlackPets.Should().Be(black);
        person.HasBlackPets.Should().Be(black > 0);
        person.NumberOfPets.Should().Be(orange + black);
        person.NumberOfOrangeAndBlackPets.Should().Be(orange + black);
        person.Description.Should().Be($"John Doe ({orange + black} pets)");
    }
}
