using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes.Incremental;

/// <summary>The scenarios of a distinct union of two many-to-many collections, for each way of writing the expression.</summary>
public abstract class ManyToManyDistinctScenarios
{
    protected abstract Expression<Func<Person, IEnumerable<string>>> ComputedExpression { get; }

    [Fact]
    public async Task TestCollectionElementAdded()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>();

        var personA = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        var personB = context!.Set<Person>().Find(PersonDbContext.PersonBId)!;
        await context.Entry(personB).Navigation(nameof(Person.Relatives)).LoadAsync();

        personB.Relatives.Add(personA);

        var changes = await context.GetChangesAsync(ComputedExpression, default, static c => c.SetIncremental());

        changes.Should().BeEmpty();
        context.Entry(personB).Navigation(nameof(Person.Friends)).IsLoaded.Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementRemoved()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>(
            seedData: async seedContext =>
            {
                var p1 = seedContext!.Set<Person>().Find(PersonDbContext.PersonAId)!;
                var p2 = seedContext!.Set<Person>().Find(PersonDbContext.PersonBId)!;
                await seedContext.Entry(p2).Navigation(nameof(Person.Relatives)).LoadAsync();
                p2.Relatives.Add(p1);
            });

        var person2 = context!.Set<Person>().Find(PersonDbContext.PersonBId)!;
        await context.Entry(person2).Navigation(nameof(Person.Friends)).LoadAsync();
        person2.Friends.Clear();

        var changes = await context.GetChangesAsync(ComputedExpression, default, static c => c.SetIncremental());

        changes.Should().BeEmpty();
        context.Entry(person2).Navigation(nameof(Person.Relatives)).IsLoaded.Should().BeFalse();
    }

    [Fact]
    public async Task TestCollectionElementRemovedInverse()
    {
        using var context = await TestDbContextFactory.Create<PersonDbContext>(
            seedData: async seedContext =>
            {
                var p1 = seedContext!.Set<Person>().Find(PersonDbContext.PersonAId)!;
                var p2 = seedContext!.Set<Person>().Find(PersonDbContext.PersonBId)!;
                await seedContext.Entry(p2).Navigation(nameof(Person.Relatives)).LoadAsync();
                p2.Relatives.Add(p1);
            });

        var personA = context!.Set<Person>().Find(PersonDbContext.PersonAId)!;
        await context.Entry(personA).Navigation(nameof(Person.FriendsInverse)).LoadAsync();
        personA.FriendsInverse.Clear();

        var changes = await context.GetChangesAsync(ComputedExpression, default, static c => c.SetIncremental());

        var person2 = context!.Set<Person>().Find(PersonDbContext.PersonBId)!;
        var pet = context!.Set<Pet>().Find(PersonDbContext.PersonAPet1Id)!;
        changes.Should().BeEmpty();
        context.Entry(person2).Navigation(nameof(Person.Relatives)).IsLoaded.Should().BeFalse();
    }
}

public class ManyToManyDistinctTests : ManyToManyDistinctScenarios
{
    protected override Expression<Func<Person, IEnumerable<string>>> ComputedExpression { get; } =
        (Person person) => person.Friends
            .Concat(person.Relatives)
            .Distinct()
            .Select(p => p.Id)
            .ToArray();
}
