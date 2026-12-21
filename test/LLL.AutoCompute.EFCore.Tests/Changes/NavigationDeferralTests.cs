using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests.Changes;

public class NavigationDeferralTests
{
    [Fact]
    public async Task ChangePropagationTarget_LoadedEntities_UpdatesLoadedOrderOnly()
    {
        var activeItemsCounts = await ActivateProductSharedByALoadedAndAnUnloadedOrder(modelBuilder => modelBuilder
            .Entity<DeferralOrderItem>()
            .Navigation(e => e.Order)
            .SetChangePropagationTarget(ChangePropagationTarget.LoadedEntities));

        activeItemsCounts.Should().Equal(1, 0);
    }

    [Fact]
    public async Task ChangePropagationTarget_LoadedEntities_OnForwardNavigation_UpdatesAllOrders()
    {
        var activeItemsCounts = await ActivateProductSharedByALoadedAndAnUnloadedOrder(modelBuilder => modelBuilder
            .Entity<DeferralOrder>()
            .Navigation(e => e.Items)
            .SetChangePropagationTarget(ChangePropagationTarget.LoadedEntities));

        // Both orders should be updated because LoadedEntities is set on the
        // forward navigation (Order.Items), not on the inverse (OrderItem.Order).
        // The inverse navigation determines propagation towards root.
        activeItemsCounts.Should().Equal(1, 1);
    }

    /// <summary>The computed ActiveItemsCount of the loaded order and of the unloaded one, after saving.</summary>
    private static async Task<int[]> ActivateProductSharedByALoadedAndAnUnloadedOrder(Action<ModelBuilder> setPropagationTarget)
    {
        await using var context = await TestDb.CreateContext(modelBuilder =>
        {
            modelBuilder.Entity<DeferralOrder>().HasMany(e => e.Items).WithOne(e => e.Order);
            modelBuilder.Entity<DeferralOrderItem>().HasOne(e => e.Product).WithMany(e => e.OrderItems);
            setPropagationTarget(modelBuilder);
            modelBuilder.Entity<DeferralOrder>().ComputedProperty(
                e => e.ActiveItemsCount,
                e => e.Items.Count(i => i.Product != null && i.Product.Active),
                c => c.NumberIncremental());
        });
        var product = new DeferralProduct { Active = false };
        context.AddRange(
            new DeferralOrder { Items = [new DeferralOrderItem { Product = product }] },
            new DeferralOrder { Items = [new DeferralOrderItem { Product = product }] });
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var loadedOrder = await context.Set<DeferralOrder>()
            .Include(e => e.Items)
            .ThenInclude(i => i.Product)
            .OrderBy(e => e.Id)
            .FirstAsync();
        loadedOrder.Items.Single().Product!.Active = true;
        await context.SaveChangesAsync();

        return await context.Set<DeferralOrder>().OrderBy(e => e.Id).Select(e => e.ActiveItemsCount).ToArrayAsync();
    }

    [Fact]
    public void ChangePropagationTarget_LoadedEntities_ThrowsForDeferredInverseNavigationsInSameComputed()
        => ShouldRejectModel(
            modelBuilder =>
            {
                var orderBuilder = modelBuilder.Entity<DeferralOrder>();
                orderBuilder.HasMany(e => e.Items).WithOne(e => e.Order);
                orderBuilder.Navigation(e => e.Items).SetChangePropagationTarget(ChangePropagationTarget.LoadedEntities);
                modelBuilder.Entity<DeferralOrderItem>()
                    .Navigation(e => e.Order).SetChangePropagationTarget(ChangePropagationTarget.LoadedEntities);
                orderBuilder.ComputedProperty(
                    e => e.ActiveItemsCount,
                    e => e.Items.Sum(i => i.Order == null ? 0 : i.Order.Items.Count),
                    c => c.NumberIncremental());
            },
            "DeferralOrder.Items", "DeferralOrderItem.Order");

    [Fact]
    public void ChangePropagationTarget_LoadedEntities_ThrowsWhenAffectsLoadedEntitiesAfterNonResolvingContext_MultiHop()
        => ShouldRejectModel(
            modelBuilder =>
            {
                ConfigureHops(modelBuilder);
                modelBuilder.Entity<HopA>()
                    .Navigation(e => e.Bs).SetChangePropagationTarget(ChangePropagationTarget.LoadedEntities);
                modelBuilder.Entity<HopC>()
                    .Navigation(e => e.Bs).SetChangePropagationTarget(ChangePropagationTarget.LoadedEntities);
            },
            "HopB.C");

    [Fact]
    public void ChangePropagationTarget_LoadedEntities_ThrowsWhenAffectsLoadedEntitiesAfterNonResolvingContext()
        => ShouldRejectModel(
            modelBuilder =>
            {
                ConfigureHops(modelBuilder);
                modelBuilder.Entity<HopA>()
                    .Navigation(e => e.Bs).SetChangePropagationTarget(ChangePropagationTarget.LoadedEntities);
                modelBuilder.Entity<HopB>()
                    .Navigation(e => e.C).SetChangePropagationTarget(ChangePropagationTarget.LoadedEntities);
            },
            "HopA.Bs", "HopC.Bs");

    [Fact]
    public void ChangePropagationTarget_LoadedEntities_DoesNotThrowWhenNavigationHasNoInverse()
        => TestDb.BuildModel(modelBuilder =>
        {
            var aBuilder = modelBuilder.Entity<HopA>();
            aBuilder.HasMany(e => e.Bs).WithOne(e => e.A);
            aBuilder.Navigation(e => e.Bs).SetChangePropagationTarget(ChangePropagationTarget.LoadedEntities);
            modelBuilder.Entity<HopC>().Ignore(e => e.Bs);
            modelBuilder.Entity<HopB>().HasOne(e => e.C).WithMany();
            aBuilder.ComputedProperty(e => e.Metric, e => e.Bs.Count(b => b.C != null), c => c.NumberIncremental());
        });

    private static void ConfigureHops(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<HopA>().HasMany(e => e.Bs).WithOne(e => e.A);
        modelBuilder.Entity<HopC>().HasMany(e => e.Bs).WithOne(e => e.C);
        modelBuilder.Entity<HopA>().ComputedProperty(
            e => e.Metric,
            e => e.Bs.Sum(b => b.C == null ? 0 : b.C.Bs.Count),
            c => c.NumberIncremental());
    }

    private static void ShouldRejectModel(Action<ModelBuilder> configureModel, params string[] navigations)
        => TestDb.GetModelError(configureModel).Should().BeOfType<InvalidOperationException>()
            .Which.Message.Should().ContainAll(["LoadedEntities", .. navigations]);

    public class DeferralOrder
    {
        public int Id { get; protected set; }
        public int ActiveItemsCount { get; set; }
        public virtual ICollection<DeferralOrderItem> Items { get; set; } = [];
    }

    public class DeferralOrderItem
    {
        public int Id { get; protected set; }
        public virtual DeferralOrder? Order { get; set; }
        public virtual DeferralProduct? Product { get; set; }
    }

    public class DeferralProduct
    {
        public int Id { get; protected set; }
        public bool Active { get; set; }
        public virtual ICollection<DeferralOrderItem> OrderItems { get; set; } = [];
    }

    public class HopA
    {
        public int Id { get; protected set; }
        public int Metric { get; set; }
        public virtual ICollection<HopB> Bs { get; set; } = [];
    }

    public class HopB
    {
        public int Id { get; protected set; }
        public virtual HopA? A { get; set; }
        public virtual HopC? C { get; set; }
    }

    public class HopC
    {
        public int Id { get; protected set; }
        public virtual ICollection<HopB> Bs { get; set; } = [];
    }
}
