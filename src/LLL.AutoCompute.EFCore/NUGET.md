# LLL.AutoCompute.EFCore

Stored computed values for Entity Framework Core that stay up to date. Say how a value is calculated once, and it is recalculated in the same `SaveChanges` that changes what it depends on.

```csharp
dbContextOptions.UseAutoCompute();
```

## Computed properties

Declare them on the entity:

```csharp
public class Cart
{
    [AutoCompute(FromMember = nameof(CalculateTotal))]
    public decimal Total { get; protected set; }

    static readonly Expression<Func<Cart, decimal>> CalculateTotal =
        c => c.Items.Sum(i => i.Quantity * i.Product.Price);
}
```

Or with the fluent API:

```csharp
modelBuilder.Entity<Cart>().ComputedProperty(
    c => c.Total,
    c => c.Items.Sum(i => i.Quantity * i.Product.Price));
```

Adding, removing or changing an item, or the price of a product, updates `Total` on the next `SaveChanges`. Navigations used in the expression need an inverse navigation.

## Incremental updates

Adjust the value from just the change, without loading a huge collection:

```csharp
modelBuilder.Entity<Post>().ComputedProperty(
    p => p.LikeCount,
    p => p.Interactions.Count(i => i.Type == InteractionType.Like),
    c => c.NumberIncremental());
```

## Computed observers

Run code when a calculated value changes, without storing it:

```csharp
modelBuilder.Entity<Cart>().ComputedObserver(
    "NotifyCartTotal",
    c => c.Items.Sum(i => i.Quantity * i.Product.Price),
    c => c.Items.Any(),
    c => c.CurrentValue(),
    async (cart, total) => Console.WriteLine($"Cart {cart.Id} now totals {total}."));
```

## More

Computed navigations, deferred updates, migration backfill and the other packages are in the [documentation on GitHub](https://github.com/lucaslorentz/auto-compute#readme).
