# ⚡ EF Core Auto Compute ![CI](https://github.com/lucaslorentz/auto-compute/workflows/CI/badge.svg) [![NuGet](https://img.shields.io/nuget/v/LLL.AutoCompute.EFCore.svg)](https://www.nuget.org/packages/LLL.AutoCompute.EFCore) [![Coverage Status](https://coveralls.io/repos/github/lucaslorentz/auto-compute/badge.svg?branch=main)](https://coveralls.io/github/lucaslorentz/auto-compute)

**Persisted computed properties for EF Core that keep themselves up to date.**

Counters, totals and aggregates are the first thing you denormalize when queries get slow, and the first thing that drifts out of sync. Tell Auto Compute how a value is calculated, once. It works out what changed and updates the stored value in the same `SaveChanges`.

[Quickstart](#quickstart) · [Packages](#packages) · [Features](#features) · [Explorer UI](#explorer-ui) · [Recompute on Access](#recompute-on-access) · [Migration Backfill](#migration-backfill)

## Why Auto Compute?

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/without-auto-compute-dark.png">
    <img src="docs/images/without-auto-compute-light.png" alt="Cart.cs without Auto Compute: four methods that only exist to call UpdateTotal(), plus UpdateTotal() itself, all marked as removed (lines starting with -):
-public void AddItem(Product product, int quantity)
-{
-    Items.Add(new CartItem(product, quantity));
-    UpdateTotal();
-}
-
-public void UpdateQuantity(CartItem item, int quantity)
-{
-    item.Quantity = quantity;
-    UpdateTotal();
-}
-
-public void RemoveItem(CartItem item)
-{
-    Items.Remove(item);
-    UpdateTotal();
-}
-
-public void ApplyCoupon(Coupon coupon)
-{
-    Coupon = coupon;
-    UpdateTotal();
-}
-
-private void UpdateTotal() =&gt;
-    Total = Items.Sum(i =&gt; i.Quantity * i.Product.Price)
-        * (1 - (Coupon != null ? Coupon.Discount : 0m));" width="408" align="top">
  </picture>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/with-auto-compute-dark.png">
    <img src="docs/images/with-auto-compute-light.png" alt="Cart.cs with Auto Compute: the same behavior, declared once (added lines start with +):
+[AutoCompute(FromMember = nameof(CalculateTotal))]
 public decimal Total { get; protected set; }
+[Expressive]
+decimal CalculateTotal() =&gt;
+    Items.Sum(i =&gt; i.Quantity * i.Product.Price)
+        * (1 - (Coupon != null ? Coupon.Discount : 0m));
Total is updated after any operation:
cart.Items.Add(new CartItem(product, 2));
item.Quantity = 3;
cart.Coupon = coupon;
And you get, for free:
- Automatic updates on every SaveChanges: anything the calculation reads, related entities included
- Incremental updates for huge collections
- Consistency checker and fixer, with a web UI
- Migration backfill: SQL that fills the existing rows when a calculation changes
- Recompute on access: reading a value right after a change returns the new one, before you save
- Observers, deferred updates, computed navigations..." width="408" align="top">
  </picture>
</p>

- **Updating by hand** (the left image above) works until one code path forgets. Auto Compute works out what to update from the expression.
- **Database computed columns** are usually limited to values from the same row. Auto Compute follows relationships.
- **Triggers and views** keep the logic in the database, in another language, outside your model and migrations.

## Quickstart

1. **Install the package:**
   ```
   dotnet add package LLL.AutoCompute.EFCore
   ```

2. **Turn it on:**
   ```csharp
   dbContextOptions.UseAutoCompute();
   ```

3. **Say how the value is calculated**, on the entity, with a data annotation (no extra package needed):
   ```csharp
   [AutoCompute(FromMember = nameof(CalculateTotal))]
   public decimal Total { get; protected set; }

   static readonly Expression<Func<Cart, decimal>> CalculateTotal =
       c => c.Items.Sum(i => i.Quantity * i.Product.Price);
   ```
   Or write it as a normal method, with the ExpressiveSharp integration (`dotnet add package LLL.AutoCompute.ExpressiveSharp`, and `UseAutoCompute(c => c.AddExpressiveSharp())` in step 2):
   ```csharp
   [AutoCompute(FromMember = nameof(CalculateTotal))]
   public decimal Total { get; protected set; }

   [Expressive]
   decimal CalculateTotal() => Items.Sum(i => i.Quantity * i.Product.Price);
   ```
   Or with the fluent API:
   ```csharp
   modelBuilder.Entity<Cart>().ComputedProperty(
       c => c.Total,
       c => c.Items.Sum(i => i.Quantity * i.Product.Price));
   ```
   More about the attribute and the other integrations in [Computed Properties](#-computed-properties).

4. **Use your data as usual:**
   ```csharp
   cart.Items.Add(new CartItem { Product = product, Quantity = 2 });
   dbContext.SaveChanges(); // Total is recalculated and saved together

   var bigCarts = await dbContext.Carts
       .Where(c => c.Total > 100)
       .ToListAsync(); // filters on the stored column, no joins
   ```

Supports **.NET 10 and 11** with **EF Core 10 and 11**.

## Packages

Start with `LLL.AutoCompute.EFCore`. The others are optional.

| Package | Add it when you want to... |
|---|---|
| [`LLL.AutoCompute.EFCore`](https://www.nuget.org/packages/LLL.AutoCompute.EFCore) | Use Auto Compute at all: computed properties, navigations and observers. |
| [`LLL.AutoCompute.ExpressiveSharp`](https://www.nuget.org/packages/LLL.AutoCompute.ExpressiveSharp) | Write the calculation as a normal method marked `[Expressive]` (enable it with `UseAutoCompute(c => c.AddExpressiveSharp())`). [More](#-computed-properties) |
| [`LLL.AutoCompute.Projectables`](https://www.nuget.org/packages/LLL.AutoCompute.Projectables) | Write the calculation as a normal method marked `[Projectable]` (enable it with `UseAutoCompute(c => c.AddProjectables())`). |
| [`LLL.AutoCompute.EFCore.Explorer`](https://www.nuget.org/packages/LLL.AutoCompute.EFCore.Explorer) | Inspect and fix your computed values in a web dashboard. [More](#explorer-ui) |
| [`LLL.AutoCompute.EFCore.Proxies`](https://www.nuget.org/packages/LLL.AutoCompute.EFCore.Proxies) | Get fresh values when you read a property, before saving (experimental). [More](#recompute-on-access) |

## Features

### 🔧 Computed Properties
A value that is always the result of an expression over the entity and its relationships. Good for counts, sums and any other aggregate.

**With a data annotation**, next to the property (like EF Core's own `[Required]`), here with the ExpressiveSharp integration:

```csharp
[AutoCompute(FromMember = nameof(CalculateTotal))]
public decimal Total { get; protected set; }

[Expressive]
decimal CalculateTotal() => Items.Sum(i => i.Quantity * i.Product.Price);
```

**Or with the fluent API:**

```csharp
modelBuilder.Entity<Cart>().ComputedProperty(
   c => c.Total, // Property to map
   c => c.Items.Sum(i => i.Quantity * i.Product.Price)); // Computed expression
```

Adding, removing or changing an item updates `Total` on the next `SaveChanges`. Navigations used in the expression need an inverse navigation (like `Product.CartItems`), and the expression can use other computed properties.

- `FromMember` names a field, property or parameterless method (of `FromType` when given). With [ExpressiveSharp](https://github.com/EFNext/ExpressiveSharp) or [Projectables](https://github.com/EFNext/EntityFrameworkCore.Projectables) (see [Packages](#packages)) it can be a normal method, as above; without an integration it must be a `static Expression<Func<TEntity, TValue>>`.
- If the fluent API also declares the property, the fluent API wins. Mistakes (no such member, wrong type) fail when the model is built, naming the property.

### ⚡ Incremental Updates
When a collection is huge, loading all of it to recount is too slow. Incremental updates adjust the stored value from just the change.

```csharp
modelBuilder.Entity<Post>().ComputedProperty(
   p => p.LikeCount, // Property to map
   p => p.Interactions.Count(i => i.Type == InteractionType.Like), // Computed expression
   c => c.NumberIncremental()); // Change calculation
```

```csharp
dbContext.Interactions.Add(new Interaction { Post = post, Type = InteractionType.Like });
dbContext.SaveChanges(); // LikeCount goes up by one, without loading the other interactions
```

### 🔗 Computed Navigations
Keep a collection of related entities in sync with an expression. Great for cloning relationships or maintaining derived collections.

```csharp
modelBuilder.Entity<Order>().ComputedNavigation(
   o => o.Items, // Navigation to map
   o => o.CloneFrom != null
     ? o.CloneFrom.Items.Select(i => new OrderItem
     {
         Product = i.Product,
         Quantity = i.Quantity
     }).ToArray()
     : o.AsComputedUntracked().Items, // Computed expression
   c => c.CurrentValue(), // Change calculation
   c => c.ReuseItemsByKey(e => new { e.Product })); // Other options
```

### 👀 Computed Observers
Run code when a calculated value changes, without storing it. Useful to notify users, log, or start a workflow.

```csharp
modelBuilder.Entity<Cart>().ComputedObserver(
   "NotifyCartTotal", // Name
   c => c.Items.Sum(i => i.Quantity * i.Product.Price), // Observed expression
   c => c.Items.Any(), // Filter
   c => c.CurrentValue(), // Change calculation
   async (cart, total) =>
   {
     Console.WriteLine($"Cart {cart.Id} now totals {total}.");
   }); // Callback
```

### 🕒 Deferred Updates
A small change can affect a lot of records: changing a product price or a shipping rule can touch thousands of orders. Deferred updates keep `SaveChanges` fast by updating only what is already loaded.

```csharp
modelBuilder.Entity<Order>()
    .Navigation(o => o.Items)
    .SetChangePropagationTarget(ChangePropagationTarget.LoadedEntities);
```

Entities already loaded in the current `DbContext` are updated during `SaveChanges`. The rest are left for you to process later, for example with a queue. What the user is editing stays consistent right away, with no large update in the request.

## How it works

Auto Compute reads each computed expression and keeps track of all the data it uses. When any of that data changes, it follows the relationships back to the entities that are affected and updates their values, during the same `SaveChanges`.

```mermaid
flowchart LR
    E[Computed expression] --> G[Data it depends on]
    S[SaveChanges] --> D[Detect changes]
    D --> T[Follow relationships back]
    G --> T
    T --> A[Affected entities]
    A --> R[Recalculate or increment]
    R --> P[Saved in the same SaveChanges]
```

## Explorer UI

A **web dashboard** to see what Auto Compute is doing in your app: browse entities, check that stored values are correct, fix stale ones, and see how changes travel through your model.

```
dotnet add package LLL.AutoCompute.EFCore.Explorer
```

```csharp
using LLL.AutoCompute.EFCore.Explorer;

services.AddAutoComputeExplorer();
app.MapAutoComputeExplorer<YourDbContext>("/auto-compute-explorer")
    .RequireAuthorization(); // it reads every record and can change them
```

> **⚠️ Protect it.** The Explorer has no authentication of its own: whoever reaches it can read every record, run parameterless methods of your entities and save recalculated values. Require authorization, as above, or map it only in development.

Then open `/auto-compute-explorer`. Everything it includes, and how to customize it, is in the [Explorer README](src/LLL.AutoCompute.EFCore.Explorer/README.md).

## Customizing expressions

To rewrite parts of the expressions Auto Compute processes, add an expression modifier with `ConfigureAnalyzer`:

```csharp
dbContextOptions.UseAutoCompute(c => c.ConfigureAnalyzer((services, analyzer) =>
    analyzer.AddExpressionModifier(new MyExpressionVisitor().Visit)));
```

It receives the services of the context. `AddDatabaseExpressionModifier` rewrites only the expressions translated to SQL, by the consistency checks and the migration backfill. The configuration runs when the model is built, and EF Core caches the model per context type, so contexts of the same type must configure Auto Compute the same way.

To support another expression generator, implement `IExpressionResolver`, which gives the body of a member, such as the one `[AutoCompute(FromMember = ...)]` points to, register it with `UseAutoCompute(c => c.AddExpressionResolver(new MyResolver()))`, and add an expression modifier for fluent expressions, as the integration packages do.

## Recompute on Access

> **⚠️ Experimental:** This feature is under active development. Its API and behavior may change in future releases.

Computed values are normally recalculated on `SaveChanges`, so reading one after changing its dependencies gives the old value until you save. With **`LLL.AutoCompute.EFCore.Proxies`**, a stale value is **recalculated when you read it**. It works through EF Core's entity proxies and only recalculates what changed.

1. **Install the package:**
   ```
   dotnet add package LLL.AutoCompute.EFCore.Proxies
   ```

2. **Enable it** (it needs `UseAutoCompute()` and at least one of `UseLazyLoadingProxies()` or `UseChangeTrackingProxies()`, in any order):
   ```csharp
   dbContextOptions
       .UseLazyLoadingProxies()
       .UseAutoCompute()
       .UseAutoComputeProxies();
   ```

3. **Make the entity proxy-friendly:**
   ```csharp
   public class Cart
   {
       public virtual int Id { get; set; }
       public virtual decimal Total { get; protected set; } // Computed property: virtual getter
       public virtual ICollection<CartItem> Items { get; set; } = new ObservableCollection<CartItem>();
   }
   // CartItem.Quantity, CartItem.Product and Product.Price are virtual too
   ```

```csharp
var cart = dbContext.Carts.Include(c => c.Items).ThenInclude(i => i.Product).First();
cart.Items.Add(dbContext.CreateProxy<CartItem>(i => { i.Product = product; i.Quantity = 1; })); // New entities: CreateProxy, not new

cart.Total; // Recalculated during the get, before SaveChanges
```

**Requirements:**
- Members a computed depends on need a `virtual` getter, and a `virtual` setter when they have one. The model is checked when the first proxy is created, and the error lists what to fix.
- Collections a computed depends on must implement `INotifyCollectionChanged` (like `ObservableCollection<T>`). Otherwise an error is logged and changes to that collection will not mark the computed as stale.
- With `UseChangeTrackingProxies()`, use `HasChangeTrackingStrategy(ChangeTrackingStrategy.ChangingAndChangedNotificationsWithOriginalValues)`, because Auto Compute reads original values.
- Entities created with `new` still have their computeds updated on `SaveChanges`, but are not recalculated on access.

## Migration Backfill

> **⚠️ Experimental:** This feature is under active development. Its API and behavior may change in future releases.

When a computed property is added or its expression changes, the rows that already exist need the new value. Auto Compute can **write the UPDATE SQL for you** in your EF Core migrations. It is off by default; to opt in:

```csharp
dbContextOptions.UseAutoCompute(c => c.EnableBackfillInMigrations());
```

```csharp
// Change a computed expression:
builder.Property(e => e.Total)
    .AutoCompute((Order e) => e.Price * e.Quantity + e.Tax); // was: e.Price * e.Quantity
```

Running `dotnet ef migrations add UpdateTotal` generates:

```csharp
// Auto-generated backfill SQL
migrationBuilder.Sql("UPDATE orders SET total = (price * quantity) + tax");
```

**Limitations**

- Expressions that reference **navigation properties** (e.g., `e.Order.Price`) may not be translatable by `ExecuteUpdate`. In those cases a comment is generated and you need to write the UPDATE SQL yourself.
- The database must be **running** during `dotnet ef migrations add`, since the SQL is captured through an interceptor.

## Contributing

```bash
dotnet build
dotnet test
```

The projects target .NET 10 and 11. See [AGENTS.md](AGENTS.md) for the conventions.

## License

MIT licensed. See [LICENSE](LICENSE) for details.
