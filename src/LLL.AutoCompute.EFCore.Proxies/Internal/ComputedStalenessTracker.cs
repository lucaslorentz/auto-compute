using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using Castle.DynamicProxy;
using LLL.AutoCompute.EFCore.Internal;
using LLL.AutoCompute.EFCore.Metadata.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging;

namespace LLL.AutoCompute.EFCore.Proxies.Internal;

/// <summary>
/// Which computed properties are stale in a context. Staleness is per computed: any change to something it depends on
/// makes every entity stale for it, and each entity is recalculated on its first read afterwards. Once the computeds of
/// the tracked entities are updated (which saving does) nothing is stale. A scoped service, one per context, which a pooled
/// context resets before it is used again.
/// </summary>
public sealed class ComputedStalenessTracker(ICurrentDbContext currentDbContext, ILoggerFactory loggerFactory) : IComputedUpdateListener, IResettableService
{
    // Nothing is checked here: a pooled context creates this to reset it even when it was never used
    private readonly DbContext _dbContext = currentDbContext.Context;
    private readonly ILogger _logger = loggerFactory.CreateLogger<ComputedStalenessTracker>();
    // Weak, so a watched collection does not outlive its entity, say after the change tracker is cleared
    private readonly ConditionalWeakTable<INotifyCollectionChanged, NotifyCollectionChangedEventHandler> _observedCollections = [];
    private readonly ConcurrentDictionary<ComputedMember, ComputedTracker> _computedTrackers = [];
    private readonly HashSet<ComputedMember> _updating = [];

    /// <summary>
    /// To call before a computed property is read: recalculates <paramref name="entity"/>'s <paramref name="computed"/>
    /// first when it is stale.
    /// </summary>
    public void RecomputeIfStale(ComputedMember computed, object entity)
    {
        if (GetOrCreateComputedTracker(computed).IsEntityStale(entity) && !_updating.Contains(computed))
        {
            // The proxy getter is synchronous, so the recalculation has to be too
            UpdateStaleComputedMember(computed, entity).GetAwaiter().GetResult();
        }
    }

    /// <summary>
    /// To call after a collection navigation that computeds depend on is read, with the collection read: starts
    /// watching it, so changes to it mark them stale.
    /// </summary>
    public void WatchCollection(EFCoreObservedNavigation observedNavigation, IEnumerable? collection)
    {
        if (collection is INotifyCollectionChanged notifyCollectionChanged)
        {
            if (!_observedCollections.TryGetValue(notifyCollectionChanged, out _))
            {
                NotifyCollectionChangedEventHandler handler = (_, _) => OnDependencyChange(observedNavigation, observedNavigation);
                notifyCollectionChanged.CollectionChanged += handler;
                _observedCollections.Add(notifyCollectionChanged, handler);
            }
        }
        else if (collection is not null)
        {
            // Not an error: reading must keep working, but changes to this collection cannot mark computeds stale
            _logger.LogError(
                "Collection navigation {Navigation} is observed by a computed property, but its value ({Type}) does not " +
                "implement INotifyCollectionChanged, so changes to it cannot mark the computed as stale. " +
                "Initialize the collection with an ObservableCollection<T>.",
                observedNavigation.ToDebugString(),
                collection.GetType().Name);
        }
    }

    /// <summary>To call after a member that computeds depend on is written: marks them as stale.</summary>
    public void MarkDependentsStale(EFCoreObservedMember observedMember)
        => OnDependencyChange(observedMember, observedMember);

    /// <summary>Nothing is stale anymore.</summary>
    public void ClearStaleness() => _computedTrackers.Clear();

    void IComputedUpdateListener.OnComputedsUpdated() => ClearStaleness();

    void IResettableService.ResetState()
    {
        // Entities of the previous use may still be around: what changes in them is no longer of this context
        foreach (var (collection, handler) in _observedCollections)
            collection.CollectionChanged -= handler;

        _observedCollections.Clear();
        _updating.Clear();
        ClearStaleness();
    }

    Task IResettableService.ResetStateAsync(CancellationToken cancellationToken)
    {
        ((IResettableService)this).ResetState();
        return Task.CompletedTask;
    }

    private ComputedTracker GetOrCreateComputedTracker(ComputedMember computedMember)
        => _computedTrackers.GetOrAdd(computedMember, static _ => new ComputedTracker());

    private void OnDependencyChange(
        EFCoreObservedMember observedMember,
        EFCoreObservedMember triggerMember,
        HashSet<EFCoreObservedMember>? visited = null)
    {
        visited ??= [];
        visited.Add(observedMember);

        foreach (var computedMember in observedMember.DependentMembers)
        {
            _logger.LogTrace("Marking {ComputedMember} as stale from {TriggerMember}",
                computedMember.ToDebugString(),
                triggerMember.ToDebugString());

            GetOrCreateComputedTracker(computedMember).OnDependencyChange();

            // A computed can be a dependency of another one
            var nestedObservedMember = computedMember.Property.GetObservedMember();
            if (nestedObservedMember is not null && !visited.Contains(nestedObservedMember))
                OnDependencyChange(nestedObservedMember, triggerMember, visited);
        }
    }

    private async Task UpdateStaleComputedMember(ComputedMember computedMember, object entity)
    {
        try
        {
            _updating.Add(computedMember);

            _logger.LogDebug("Updating value before reading {ComputedMember}", computedMember.ToDebugString());

            await computedMember.FixAsync(entity, _dbContext);

            GetOrCreateComputedTracker(computedMember).OnEntityUpdated(entity);
        }
        finally
        {
            _updating.Remove(computedMember);
        }
    }

    private sealed class ComputedTracker
    {
        private bool _changed;
        private readonly HashSet<object> _updated = new(ReferenceEqualityComparer.Instance);

        public void OnDependencyChange()
        {
            _changed = true;
            _updated.Clear();
        }

        public void OnEntityUpdated(object entity) => _updated.Add(entity);

        public bool IsEntityStale(object entity) => _changed && !_updated.Contains(entity);
    }
}
