using System.Linq.Expressions;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class OneToOneInverseTests : PersonTests
{
    private static readonly Expression<Func<Pet, string?>> _favoritePetOwnerName =
        pet => pet.FavoritePetInverse != null ? pet.FavoritePetInverse.FirstName : null;

    [Fact]
    public async Task TestReferenceSet()
    {
        var (person, pet) = (Context.PersonA, Context.PetA1);
        person.FavoritePet = pet;

        (await GetChanges(_favoritePetOwnerName, c => c.ValueChange())).ShouldBe((pet, new(null, "John")));
    }

    [Fact]
    public async Task TestInverseReferenceSet()
    {
        var (person, pet) = (Context.PersonA, Context.PetA1);
        pet.FavoritePetInverse = person;

        (await GetChanges(_favoritePetOwnerName, c => c.ValueChange())).ShouldBe((pet, new(null, "John")));
    }

    [Fact]
    public async Task TestReferencedEntityModified()
    {
        var (person, pet) = await SaveFavoritePet();
        person.FirstName = "Modified";

        (await GetChanges(_favoritePetOwnerName, c => c.ValueChange())).ShouldBe((pet, new("John", "Modified")));
    }

    [Fact]
    public async Task TestReferenceUnset()
    {
        var (person, pet) = await SaveFavoritePet();
        person.FavoritePet = null;

        (await GetChanges(_favoritePetOwnerName, c => c.ValueChange())).ShouldBe((pet, new("John", null)));
    }

    [Fact]
    public async Task TestReferenceUnsetInverse()
    {
        var (person, pet) = await SaveFavoritePet();
        pet.FavoritePetInverse = null;

        (await GetChanges(_favoritePetOwnerName, c => c.ValueChange())).ShouldBe((pet, new("John", null)));
    }

    private async Task<(Person, Pet)> SaveFavoritePet()
    {
        var (person, pet) = (Context.PersonA, Context.PetA1);
        person.FavoritePet = pet;
        await Context.SaveChangesAsync();
        return (person, pet);
    }
}
