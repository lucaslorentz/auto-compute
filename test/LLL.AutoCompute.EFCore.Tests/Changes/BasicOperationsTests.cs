using System.Linq.Expressions;
using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class BasicOperationsTests : PersonTests
{
    private static readonly Expression<Func<Person, string?>> _fullName =
        person => person.FirstName + " " + person.LastName;

    [Fact]
    public async Task TestCreate()
    {
        var person = new Person { Id = "New", FirstName = "Jane", LastName = "Doe" };
        Context.Add(person);

        (await GetChanges(_fullName, c => c.ValueChange())).ShouldBe((person, new(null, "Jane Doe")));
    }

    [Fact]
    public async Task TestModified()
    {
        Context.PersonA.FirstName = "Modified";

        (await GetChanges(_fullName, c => c.ValueChange())).ShouldBe((Context.PersonA, new("John Doe", "Modified Doe")));
    }

    [Fact]
    public async Task TestRemove()
    {
        Context.Remove(Context.PersonA);

        (await GetChanges(_fullName, c => c.ValueChange())).Should().BeEmpty();
    }
}
