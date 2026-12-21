using System.Linq.Expressions;
using AwesomeAssertions;
using LLL.AutoCompute.ChangeCalculators;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class OneToOneInverseTests
{
    private static readonly Expression<Func<Pet, string?>> _computedExpression = pet => pet.FavoritePetInverse != null ? pet.FavoritePetInverse.FirstName : null;

    [Fact]
    public async Task TestReferenceSet()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var pet = context!.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        person.FavoritePet = pet;

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(), (pet, new ValueChange<string?>(null, "John")));
    }

    [Fact]
    public async Task TestInverseReferenceSet()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var pet = context!.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        pet.FavoritePetInverse = person;

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(), (pet, new ValueChange<string?>(null, "John")));
    }

    [Fact]
    public async Task TestReferencedEntityModified()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var pet = context!.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        person.FavoritePet = pet;
        await context.SaveChangesAsync();

        person.FirstName = "Modified";

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(),
            (pet, new ValueChange<string?>("John", "Modified")));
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

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(), (pet, new ValueChange<string?>("John", null)));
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

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(), (pet, new ValueChange<string?>("John", null)));
    }
}
