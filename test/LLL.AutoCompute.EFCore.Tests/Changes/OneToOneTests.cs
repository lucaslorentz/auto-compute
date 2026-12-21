using System.Linq.Expressions;
using AwesomeAssertions;
using LLL.AutoCompute.ChangeCalculators;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class OneToOneTests
{
    private static readonly Expression<Func<Person, PetColor?>> _computedExpression = person => person.FavoritePet != null ? person.FavoritePet.Color : null;

    [Fact]
    public async Task TestReferenceSet()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var pet = context!.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        person.FavoritePet = pet;

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(),
            (person, new ValueChange<PetColor?>(null, PetColor.Orange)));
    }

    [Fact]
    public async Task TestInverseReferenceSet()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var pet = context!.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        pet.FavoritePetInverse = person;

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(),
            (person, new ValueChange<PetColor?>(null, PetColor.Orange)));
    }

    [Fact]
    public async Task TestReferencedEntityModified()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var pet = context!.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        person.FavoritePet = pet;
        await context.SaveChangesAsync();

        pet.Color = PetColor.Black;

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(),
            (person, new ValueChange<PetColor?>(PetColor.Orange, PetColor.Black)));
    }

    [Fact]
    public async Task TestReferenceUnset()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var pet = context!.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        person.FavoritePet = pet;
        await context.SaveChangesAsync();

        person.FavoritePet = null;

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(),
            (person, new ValueChange<PetColor?>(PetColor.Orange, null)));
    }

    [Fact]
    public async Task TestReferenceUnsetInverse()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var pet = context!.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        person.FavoritePet = pet;
        await context.SaveChangesAsync();

        pet.FavoritePetInverse = null;

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(),
            (person, new ValueChange<PetColor?>(PetColor.Orange, null)));
    }
}
