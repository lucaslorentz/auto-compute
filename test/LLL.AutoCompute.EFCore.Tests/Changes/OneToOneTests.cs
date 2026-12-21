using System.Linq.Expressions;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class OneToOneTests : PersonTests
{
    private static readonly Expression<Func<Person, PetColor?>> _favoritePetColor =
        person => person.FavoritePet != null ? person.FavoritePet.Color : null;

    [Fact]
    public async Task TestReferenceSet()
    {
        var (person, pet) = (Context.PersonA, Context.PetA1);
        person.FavoritePet = pet;

        (await GetChanges(_favoritePetColor, c => c.ValueChange())).ShouldBe((person, new(null, PetColor.Orange)));
    }

    [Fact]
    public async Task TestInverseReferenceSet()
    {
        var (person, pet) = (Context.PersonA, Context.PetA1);
        pet.FavoritePetInverse = person;

        (await GetChanges(_favoritePetColor, c => c.ValueChange())).ShouldBe((person, new(null, PetColor.Orange)));
    }

    [Fact]
    public async Task TestReferencedEntityModified()
    {
        var (person, pet) = await SaveFavoritePet();
        pet.Color = PetColor.Black;

        (await GetChanges(_favoritePetColor, c => c.ValueChange())).ShouldBe((person, new(PetColor.Orange, PetColor.Black)));
    }

    [Fact]
    public async Task TestReferenceUnset()
    {
        var (person, pet) = await SaveFavoritePet();
        person.FavoritePet = null;

        (await GetChanges(_favoritePetColor, c => c.ValueChange())).ShouldBe((person, new(PetColor.Orange, null)));
    }

    [Fact]
    public async Task TestReferenceUnsetInverse()
    {
        var (person, pet) = await SaveFavoritePet();
        pet.FavoritePetInverse = null;

        (await GetChanges(_favoritePetColor, c => c.ValueChange())).ShouldBe((person, new(PetColor.Orange, null)));
    }

    private async Task<(Person, Pet)> SaveFavoritePet()
    {
        var (person, pet) = (Context.PersonA, Context.PetA1);
        person.FavoritePet = pet;
        await Context.SaveChangesAsync();
        return (person, pet);
    }
}
