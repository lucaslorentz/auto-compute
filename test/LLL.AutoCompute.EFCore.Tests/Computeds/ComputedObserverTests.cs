using System.Linq.Expressions;
using AwesomeAssertions;
using LLL.AutoCompute.ChangeCalculators;

namespace LLL.AutoCompute.EFCore.Tests.Computeds;

public class ComputedObserverTests
{
    [Fact]
    public async Task TestObservePropertiesCurrentValue()
    {
        using var context = await CreateContextWithObserver(
            (Person p) => p.FirstName + " " + p.LastName,
            c => c.CurrentValue(),
            out var observedChanges);

        var person = new Person { Id = "New", FirstName = "Jane", LastName = "Doe" };
        context.Add(person);

        await context.SaveChangesAsync();

        observedChanges.Should().BeEquivalentTo([
            (person, "Jane Doe")
        ]);
    }
    [Fact]
    public async Task TestObservePropertiesVoid()
    {
        using var context = await CreateContextWithObserver(
            (Person p) => p.FirstName + " " + p.LastName,
            c => c.Void(),
            out var observedChanges);

        var person = new Person { Id = "New", FirstName = "Jane", LastName = "Doe" };
        context.Add(person);

        await context.SaveChangesAsync();

        observedChanges.Should().BeEquivalentTo([
            (person, new VoidChange())
        ]);
    }

    [Fact]
    public async Task TestObserveCollectionsCurrentValue()
    {
        using var context = await CreateContextWithObserver(
            (Person p) => p.Pets.Where(p => p.Color == PetColor.Orange),
            c => c.CurrentValue(),
            out var observedChanges);

        var person = context.Set<Person>().Find(PersonDbContext.PersonAId)!;

        var pet1 = context.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;

        var newPet = new Cat { Id = "New", Color = PetColor.Orange };
        person.Pets.Add(newPet);

        await context.SaveChangesAsync();

        observedChanges.Should().BeEquivalentTo([
            (person, new Pet[] { pet1, newPet })
        ]);
    }

    [Fact]
    public async Task TestObserveCollectionsCurrentValueIncremental()
    {
        using var context = await CreateContextWithObserver(
            (Person p) => p.Pets.Where(p => p.Color == PetColor.Orange),
            c => c.CurrentValueIncremental(),
            out var observedChanges);

        var person = context.Set<Person>().Find(PersonDbContext.PersonAId)!;

        var newPet = new Cat { Id = "New", Color = PetColor.Orange };
        person.Pets.Add(newPet);

        await context.SaveChangesAsync();

        observedChanges.Should().BeEquivalentTo([
            (person, new Pet[] { newPet })
        ]);
    }

    [Fact]
    public async Task TestObserveCollectionsSetIncremental()
    {
        using var context = await CreateContextWithObserver(
            (Person p) => p.Pets.Where(p => p.Color == PetColor.Orange),
            c => c.SetIncremental(),
            out var observedChanges);

        var person = context.Set<Person>().Find(PersonDbContext.PersonAId)!;

        var newPet = new Cat { Id = "New", Color = PetColor.Orange };
        person.Pets.Add(newPet);

        await context.SaveChangesAsync();

        observedChanges.Should().BeEquivalentTo([
            (person, new SetChange<Pet> {
                Added = [newPet],
                Removed = []
            })
        ]);
    }

    [Fact]
    public async Task TestObserveCollectionsNumberIncremental()
    {
        using var context = await CreateContextWithObserver(
            (Person p) => p.Pets.Where(p => p.Color == PetColor.Orange).Count(),
            c => c.NumberIncremental(),
            out var observedChanges);

        var person = context.Set<Person>().Find(PersonDbContext.PersonAId)!;

        var newPet = new Cat { Id = "New", Color = PetColor.Orange };
        person.Pets.Add(newPet);

        await context.SaveChangesAsync();

        observedChanges.Should().BeEquivalentTo([
            (person, 1)
        ]);
    }

    [Fact]
    public async Task TestObserveUntrackedConditionalNavigationOnAddedEntityIncremental()
    {
        using var context = await CreateContextWithObserver(
            (Pet p) => p.AsComputedUntracked()
                .Owner != null
                    ? p.AsComputedUntracked().Owner!.Pets.AsComputedTracked().Select(x => x.Color)
                    : p.AsComputedUntracked().FavoritePetInverse!.Pets.AsComputedTracked().Select(x => x.Color),
            c => c.CurrentValueIncremental(),
            out var observedChanges);

        var person = context.Set<Person>().Find(PersonDbContext.PersonAId)!;

        var newPet = new Cat { Id = "New", Color = PetColor.Orange, FavoritePetInverse = person };
        context.Add(newPet);

        await context.SaveChangesAsync();

        // A new entity is entirely new, so the incremental result must match the full one
        observedChanges.Should().ContainSingle();
        observedChanges[0].Item1.Should().BeSameAs(newPet);
        observedChanges[0].Item2.Should().BeEquivalentTo([PetColor.Orange]);
    }

    [Fact]
    public async Task TestObserveUntrackedConditionalNavigationOnAddedEntityFull()
    {
        using var context = await CreateContextWithObserver(
            (Pet p) => p.AsComputedUntracked()
                .Owner != null
                    ? p.AsComputedUntracked().Owner!.Pets.AsComputedTracked().Select(x => x.Color)
                    : p.AsComputedUntracked().FavoritePetInverse!.Pets.AsComputedTracked().Select(x => x.Color),
            c => c.CurrentValue(),
            out var observedChanges);

        var person = context.Set<Person>().Find(PersonDbContext.PersonAId)!;

        var newPet = new Cat { Id = "New", Color = PetColor.Orange, FavoritePetInverse = person };
        context.Add(newPet);

        await context.SaveChangesAsync();

        observedChanges.Should().ContainSingle();
        observedChanges[0].Item1.Should().BeSameAs(newPet);
        observedChanges[0].Item2.Should().BeEquivalentTo([PetColor.Orange]);
    }

    [Fact]
    public async Task TestObserveTrackedConditionalNavigationOnAddedEntityIncremental()
    {
        using var context = await CreateContextWithObserver(
            (Pet p) => p.Owner != null
                ? p.Owner!.Pets.Select(x => x.Color)
                : p.FavoritePetInverse!.Pets.Select(x => x.Color),
            c => c.CurrentValueIncremental(),
            out var observedChanges);

        var person = context.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var newPet = new Cat { Id = "New", Color = PetColor.Orange, FavoritePetInverse = person };
        context.Add(newPet);

        await context.SaveChangesAsync();

        observedChanges.Should().ContainSingle();
        observedChanges[0].Item2.Should().BeEquivalentTo([PetColor.Orange]);
    }

    [Fact]
    public async Task TestObserveUntrackedReferenceOnAddedEntityWithOwnerIncremental()
    {
        using var context = await CreateContextWithObserver(
            (Pet p) => p.AsComputedUntracked().Owner!.Pets.AsComputedTracked().Select(x => x.Color),
            c => c.CurrentValueIncremental(),
            out var observedChanges);

        var person = context.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var existingColors = person.Pets.Select(x => x.Color).ToList();
        var newPet = new Cat { Id = "New", Color = PetColor.Orange, Owner = person };
        context.Add(newPet);

        await context.SaveChangesAsync();

        observedChanges.Should().Contain(x => x.Item1 == newPet);
        observedChanges.Single(x => x.Item1 == newPet).Item2
            .Should().BeEquivalentTo(existingColors.Append(PetColor.Orange));
    }

    [Fact]
    public async Task TestObserveUntrackedReferenceReassignedOnExistingEntityIncremental()
    {
        using var context = await CreateContextWithObserver(
            (Pet p) => p.AsComputedUntracked().Owner!.Pets.AsComputedTracked().Select(x => x.Color),
            c => c.CurrentValueIncremental(),
            out var observedChanges);

        var pet = context.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        var other = context.Set<Person>().First(p => p.Id != PersonDbContext.PersonAId);
        pet.Owner = other;

        await context.SaveChangesAsync();

        // Untracked: reassigning the reference is not observed
        observedChanges.Should().BeEmpty();
    }

    [Fact]
    public async Task TestObserveUntrackedConditionalNavigationOnRemovedEntityIncremental()
    {
        using var context = await CreateContextWithObserver(
            (Pet p) => p.AsComputedUntracked().Owner!.Pets.AsComputedTracked().Select(x => x.Color),
            c => c.CurrentValueIncremental(),
            out var observedChanges);

        var pet = context.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        _ = pet.Owner;
        context.Remove(pet);

        var act = () => context.SaveChangesAsync();

        await act.Should().NotThrowAsync();
    }

    private static Task<PersonDbContext> CreateContextWithObserver<TEntity, TChange, TValue>(
        Expression<Func<TEntity, TChange>> observerExpression,
        ChangeCalculatorSelector<TChange, TValue> calculationSelector,
        out List<(TEntity, TValue?)> observedChanges)
        where TEntity : class
    {
        var localObservedChanges = observedChanges = [];

        return CreateContext();

        async Task<PersonDbContext> CreateContext()
        {
            var context = await TestDbContextFactory.Create(o => new PersonDbContext(o, new PersonDbContextParams
            {
                SetupObservers = modelBuilder =>
                {
                    modelBuilder.Entity<TEntity>()
                        .ComputedObserver(
                            "TestObserver",
                            observerExpression,
                            null,
                            calculationSelector,
                            async (p, value) =>
                            {
                                localObservedChanges.Add((p, value));
                            });
                }
            }));

            // Ignore changes observed during seed
            localObservedChanges.Clear();

            return context;
        }
    }
}
