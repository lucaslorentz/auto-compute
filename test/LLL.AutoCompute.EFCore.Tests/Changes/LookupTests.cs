using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class LookupTests : PersonTests
{
    [Fact]
    public async Task TestLookupKeys()
    {
        var pet = Context.PetA1;
        pet.Color = PetColor.Other;

        var changes = await GetChanges(
            (Person person) => person.Pets.ToLookup(p => p).Where(kv => kv.Key.Color != null).Count(),
            c => c.CurrentValue());

        changes.Keys.Should().BeEquivalentTo([pet.Owner]);
    }

    [Fact]
    public async Task TestLookupValue()
    {
        var pet = Context.PetA1;
        pet.Color = PetColor.Other;

        var changes = await GetChanges(
            (Person person) => person.Pets.ToLookup(p => p.Id).Where(kv => kv.Any(p => p.Color != null)).Count(),
            c => c.CurrentValue());

        changes.Keys.Should().BeEquivalentTo([pet.Owner]);
    }
}
