using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Computeds;

/// <summary>What saving does to the computeds over a person's collections, for each way of calculating them.</summary>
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

    [Fact]
    public async Task TestFriendAdded()
    {
        var personB = GetPersonBWithInitialComputeds();
        var newPerson = new Person { Id = "New" };
        personB.Friends.Add(newPerson);
        await Context.SaveChangesAsync();

        ShouldHaveConnections(personB, friends: 2, colleagues: 1, relatives: 0, distinctFriendRelatives: 2);
        ShouldHaveConnections(newPerson, friends: 0, colleagues: 0, relatives: 0, distinctFriendRelatives: 0);
    }

    [Fact]
    public async Task TestFriendRemoved()
    {
        var personB = GetPersonBWithInitialComputeds();
        await Load(personB, nameof(Person.Friends));
        personB.Friends.RemoveAt(0);
        await Context.SaveChangesAsync();

        ShouldHaveConnections(personB, friends: 0, colleagues: 1, relatives: 0, distinctFriendRelatives: 0);
    }

    [Fact]
    public async Task TestColleagueAdded()
    {
        var personB = GetPersonBWithInitialComputeds();
        personB.Colleagues.Add(new Person { Id = "New" });
        await Context.SaveChangesAsync();

        ShouldHaveConnections(personB, friends: 1, colleagues: 2, relatives: 0, distinctFriendRelatives: 1);
    }

    [Fact]
    public async Task TestColleagueRemoved()
    {
        var personB = GetPersonBWithInitialComputeds();
        await Load(personB, nameof(Person.Colleagues));
        personB.Colleagues.RemoveAt(0);
        await Context.SaveChangesAsync();

        ShouldHaveConnections(personB, friends: 1, colleagues: 0, relatives: 0, distinctFriendRelatives: 1);
    }

    [Fact]
    public async Task TestNewRelativeAdded()
    {
        var personB = GetPersonBWithInitialComputeds();
        personB.Relatives.Add(new Person { Id = "New" });
        await Context.SaveChangesAsync();

        ShouldHaveConnections(personB, friends: 1, colleagues: 1, relatives: 1, distinctFriendRelatives: 2);
    }

    [Fact]
    public async Task TestFriendAddedAsRelative_ThenRemovedAsFriend()
    {
        var personB = GetPersonBWithInitialComputeds();
        personB.Relatives.Add(Context.PersonA);
        await Context.SaveChangesAsync();

        // The same person in both collections counts once
        ShouldHaveConnections(personB, friends: 1, colleagues: 1, relatives: 1, distinctFriendRelatives: 1);

        await Load(personB, nameof(Person.Friends));
        personB.Friends.Remove(Context.PersonA);
        await Context.SaveChangesAsync();

        ShouldHaveConnections(personB, friends: 0, colleagues: 1, relatives: 1, distinctFriendRelatives: 1);
    }

    protected Person GetPersonAWithInitialComputeds()
    {
        var person = Context.PersonA;
        person.FullName.Should().Be("John Doe");
        ShouldHavePets(person, orange: 1, black: 0);
        return person;
    }

    private Person GetPersonBWithInitialComputeds()
    {
        var person = Context.PersonB;
        ShouldHaveConnections(person, friends: 1, colleagues: 1, relatives: 0, distinctFriendRelatives: 1);
        return person;
    }

    private static void ShouldHaveConnections(Person person, int friends, int colleagues, int relatives, int distinctFriendRelatives)
    {
        person.FriendsCount.Should().Be(friends);
        person.ColleaguesCount.Should().Be(colleagues);
        person.RelativesCount.Should().Be(relatives);
        person.DistinctFriendRelativesCount.Should().Be(distinctFriendRelatives);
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
