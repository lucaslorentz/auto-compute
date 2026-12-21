using AwesomeAssertions;

namespace LLL.AutoCompute.EFCore.Tests;

public static class ChangesAssertions
{
    /// <summary>
    /// Asserts that the changes are exactly these. Being called on the changes, its arguments are evaluated after them: an
    /// entity that is loaded only to be compared is still untracked when the changes are calculated.
    /// </summary>
    public static void ShouldBe<TEntity, TChange>(
        this IReadOnlyDictionary<TEntity, TChange> changes,
        params (TEntity Entity, TChange Change)[] expected) where TEntity : class
        => changes.Should().BeEquivalentTo(expected.ToDictionary(e => e.Entity, e => e.Change));
}
