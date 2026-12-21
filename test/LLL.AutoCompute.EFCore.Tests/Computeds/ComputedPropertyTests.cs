using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Computeds;

public class ComputedPropertyTests()
    : PersonComputedsScenarios(new PersonDbContextParams(), useLazyLoadingProxies: true, loadsPets: true)
{
    [Fact]
    public async Task TestPropertyModified()
    {
        var person = GetPersonAWithInitialComputeds();
        person.FirstName = "Jane";
        await Context.SaveChangesAsync();

        person.FullName.Should().Be("Jane Doe");
        person.Description.Should().Be("Jane Doe (1 pets)");
        IsLoaded(person, nameof(Person.Pets)).Should().BeFalse();
    }
}
