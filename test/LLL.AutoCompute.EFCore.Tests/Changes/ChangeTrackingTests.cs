using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class ChangeTrackingTests : PersonTests
{
    [Fact]
    public async Task Property()
    {
        Context.PersonA.FirstName = "Modified";

        var changes = await GetChanges(
            (Person p) => p.AsComputedUntracked().AsComputedTracked().FirstName + " " + p.LastName,
            c => c.CurrentValue());
        changes.Should().HaveCount(1);

        changes = await GetChanges(
            (Person p) => p.AsComputedUntracked().FirstName + " " + p.LastName,
            c => c.CurrentValue());
        changes.Should().BeEmpty();
    }

    [Fact]
    public async Task Collection()
    {
        var person = Context.PersonA;
        await Load(person, nameof(Person.Pets));
        person.Pets.Clear();

        var changes = await GetChanges(
            (Person p) => p.AsComputedUntracked().AsComputedTracked().Pets.Count(p => p.Color == PetColor.Orange),
            c => c.CurrentValue());
        changes.Should().HaveCount(1);

        changes = await GetChanges(
            (Person p) => p.AsComputedUntracked().Pets.Count(p => p.Color == PetColor.Orange),
            c => c.CurrentValue());
        changes.Should().BeEmpty();
    }

    [Fact]
    public async Task CollectionItemProperty()
    {
        Context.PetA1.Color = PetColor.Other;

        var changes = await GetChanges(
            (Person p) => p.Pets.Count(p => p.AsComputedUntracked().AsComputedTracked().Color == PetColor.Orange && p is Cat),
            c => c.CurrentValue());
        changes.Should().HaveCount(1);

        changes = await GetChanges(
            (Person p) => p.Pets.Count(p => p.AsComputedUntracked().Color == PetColor.Orange && p is Cat),
            c => c.CurrentValue());
        changes.Should().BeEmpty();
    }
}
