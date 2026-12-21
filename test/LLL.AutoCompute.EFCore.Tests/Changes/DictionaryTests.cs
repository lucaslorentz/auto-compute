using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class DictionaryTests : PersonTests
{
    [Fact]
    public async Task TestDictionaryKey()
    {
        var pet = Context.PetA1;
        pet.Color = PetColor.Other;

        var changes = await GetChanges(
            (Person person) => person.Pets.ToDictionary(p => p).Where(kv => kv.Key.Color != null).Count(),
            c => c.CurrentValue());

        changes.Keys.Should().BeEquivalentTo([pet.Owner]);
    }

    [Fact]
    public async Task TestDictionaryValue()
    {
        var pet = Context.PetA1;
        pet.Color = PetColor.Other;

        var changes = await GetChanges(
            (Person person) => person.Pets.ToDictionary(p => p.Id).Where(kv => kv.Value.Color != null).Count(),
            c => c.CurrentValue());

        changes.Keys.Should().BeEquivalentTo([pet.Owner]);
    }
}
