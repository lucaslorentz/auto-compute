using System.Linq.Expressions;
using AwesomeAssertions;
using LLL.AutoCompute.ChangeCalculators;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class FilteredCollectionTests
{
    private static readonly Expression<Func<Person, int>> _computedExpression = person => person.Pets.Where(p => p.Color == PetColor.Orange).Count();

    [Fact]
    public async Task TestCollectionElementAdded()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var pet = new Cat { Id = "New", Color = PetColor.Orange };
        person.Pets.Add(pet);

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(), (person, new ValueChange<int>(1, 2)));
    }

    [Fact]
    public async Task TestCollectionElementAddedInverse()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var pet = new Cat { Id = "New", Color = PetColor.Orange, Owner = person };
        context.Add(pet);

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(), (person, new ValueChange<int>(1, 2)));
    }

    [Fact]
    public async Task TestCollectionElementModified()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var pet = context!.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        pet.Color = PetColor.Other;

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(), (pet.Owner!, new ValueChange<int>(1, 0)));
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var pet = context!.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        person.Pets.Remove(pet);

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(), (person, new ValueChange<int>(1, 0)));
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var pet = context!.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        pet.Owner = null;

        await context.ShouldHaveChanges(_computedExpression, static c => c.ValueChange(), (person, new ValueChange<int>(1, 0)));
    }

    [Fact]
    public async Task DeltaChangesTest()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var person = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;

        var changesProvider = context.GetChangesProvider(_computedExpression, default, static c => c.ValueChange())!;

        // Add a cat
        person.Pets.Add(new Cat { Id = "New", Color = PetColor.Orange });
        await changesProvider.ShouldHaveChanges((person, new ValueChange<int>(1, 2)));

        // No other change
        await changesProvider.ShouldHaveNoChanges();

        // Remove a cat
        person.Pets.RemoveAt(0);
        await changesProvider.ShouldHaveChanges((person, new ValueChange<int>(2, 1)));
    }
}
