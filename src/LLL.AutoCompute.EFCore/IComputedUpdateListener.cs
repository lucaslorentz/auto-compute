namespace LLL.AutoCompute.EFCore;

/// <summary>
/// A service of the context's internal service provider that is told when the computed properties of the tracked
/// entities were brought up to date, by <c>UpdateComputedsAsync</c> (which <c>SaveChanges</c> calls, or the caller
/// does explicitly).
/// </summary>
public interface IComputedUpdateListener
{
    /// <summary>Called after every computed of the tracked entities was updated. Not called when updating failed.</summary>
    void OnComputedsUpdated();
}
