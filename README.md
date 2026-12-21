# ⚡ EF Core Auto Compute ![CI](https://github.com/lucaslorentz/auto-compute/workflows/CI/badge.svg) [![NuGet](https://img.shields.io/nuget/v/LLL.AutoCompute.EFCore.svg)](https://www.nuget.org/packages/LLL.AutoCompute.EFCore) [![Coverage Status](https://coveralls.io/repos/github/lucaslorentz/auto-compute/badge.svg?branch=main)](https://coveralls.io/github/lucaslorentz/auto-compute)

**Persisted computed properties for EF Core that keep themselves up to date.**

Counters, totals and aggregates are the first thing you denormalize when queries get slow, and the first thing that drifts out of sync. Tell Auto Compute how a value is calculated, once. It works out what changed and updates the stored value in the same `SaveChanges`.

[Quickstart](#quickstart) · [Packages](#packages) · [Features](#features) · [Declare it on the entity](#declaring-with-attributes) · [Explorer UI](#explorer-ui) · [Experimental](#experimental)

<table>
<tr><th>Delete all this code...</th><th>...and have this</th></tr>
<tr><td>

```diff
 void AddToCart(Cart cart, Product product, int quantity)
 {
     cart.Items.Add(new CartItem(product, quantity));
-    UpdateCartTotal(cart);
 }

 void UpdateQuantity(CartItem item, int quantity)
 {
     item.Quantity = quantity;
-    UpdateCartTotal(item.Cart);
 }

 void RemoveFromCart(CartItem item)
 {
     item.Cart.Items.Remove(item);
-    UpdateCartTotal(item.Cart);
 }

 void ApplyCoupon(Cart cart, Coupon coupon)
 {
     cart.Coupon = coupon;
-    UpdateCartTotal(cart);
 }
```

</td><td>

```diff
+ // in Cart
+ [AutoCompute(FromMember = nameof(CalculateTotal))]
+ public decimal Total { get; protected set; }
+
+ [Expressive]
+ decimal CalculateTotal() =>
+     Items.Sum(i => i.Quantity * i.Product.Price)
+         * (1 - (Coupon != null ? Coupon.Discount : 0m));
```

</td></tr>
</table>

(The right side uses the [ExpressiveSharp integration](#integrations); there is also a [fluent version](#computed-properties).)

Ever shipped a cart total that didn't add up? Every place that can change it is something you have to remember. With Auto Compute, adding or removing an item, changing a quantity or applying a coupon updates `Total`, in the same `SaveChanges`.

## Quickstart

1. **Install the package:**
   ```
   dotnet add package LLL.AutoCompute.EFCore
   ```

2. **Turn it on:**
   ```csharp
   dbContextOptions.UseAutoCompute();
   ```

3. **Say how the value is calculated:**
   ```csharp
   modelBuilder.Entity<Person>().ComputedProperty(
       p => p.NumberOfCats,
       p => p.Pets.Count(pet => pet.Type == PetType.Cat));
   ```
   Prefer to write it on the entity itself? See [Declare it on the entity](#declaring-with-attributes).

4. **Use your data as usual:**
   ```csharp
   person.Pets.Add(new Pet { Type = PetType.Cat });
   dbContext.SaveChanges(); // NumberOfCats is recalculated and saved together

   var catPeople = await dbContext.People
       .Where(p => p.NumberOfCats > 2)
       .ToListAsync(); // filters on the stored column, no joins
   ```

Supports **.NET 10 and 11** with **EF Core 10 and 11**.

## Packages

Start with `LLL.AutoCompute.EFCore`. The others are optional.

| Package | Add it when you want to... |
|---|---|
| [`LLL.AutoCompute.EFCore`](https://www.nuget.org/packages/LLL.AutoCompute.EFCore) | Use Auto Compute at all: computed properties, navigations and observers. |
| [`LLL.AutoCompute.ExpressiveSharp`](https://www.nuget.org/packages/LLL.AutoCompute.ExpressiveSharp) | Write the calculation as a normal method marked `[Expressive]`. [More](#integrations) |
| [`LLL.AutoCompute.Projectables`](https://www.nuget.org/packages/LLL.AutoCompute.Projectables) | Write the calculation as a normal method marked `[Projectable]`. [More](#integrations) |
| [`LLL.AutoCompute.EFCore.Explorer`](https://www.nuget.org/packages/LLL.AutoCompute.EFCore.Explorer) | Inspect and fix your computed values in a web dashboard. [More](#explorer-ui) |
| [`LLL.AutoCompute.EFCore.Proxies`](https://www.nuget.org/packages/LLL.AutoCompute.EFCore.Proxies) | Get fresh values when you read a property, before saving (experimental). [More](#recompute-on-access) |

## Why Auto Compute?

Denormalizing is a **powerful performance optimization**: you do a little more work when writing so reads get much cheaper. The hard part is keeping the copies correct, and that is the part Auto Compute takes over.

- 🚀 **Faster reads**  
  Store the derived value once, then filter, sort and page on a plain column instead of joining and calculating on every query.
- 🔄 **Always consistent**  
  Values are recalculated when anything they depend on changes, related entities included, in the same `SaveChanges`.
- 💡 **One definition**  
  The calculation lives in one place, not in update code scattered around your app.

**How it compares**

- **Updating by hand** (the left side above) works until one code path forgets. Auto Compute works out what to update from the expression.
- **Database computed columns** are usually limited to values from the same row. Auto Compute follows relationships.
- **Triggers and views** keep the logic in the database, in another language, outside your model and migrations.

## Features

### 🔧 Computed Properties
A value that is always the result of an expression over the entity and its relationships. Good for counts, sums and any other aggregate.

```csharp
modelBuilder.Entity<Person>().ComputedProperty(
   p => p.NumberOfCats, // Property to map
   p => p.Pets.Count(pet => pet.Type == PetType.Cat)); // Computed expression
```

Adding a cat, removing one, or changing the type of a pet updates `NumberOfCats` on the next `SaveChanges`.

The expression can use properties and navigations of related entities, and even other computed properties. A navigation used in the expression needs an inverse navigation (like `Coupon.Carts`), which is how Auto Compute finds the entities to update when the related one changes.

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
modelBuilder.Entity<Person>().ComputedObserver(
   p => p.Pets.Count(x => x.Type == PetType.Cat), // Observed expression
   p => p.IsActive, // Filter
   c => c.CurrentValue(), // Change calculation
   async (person, numberOfCats) =>
   {
     Console.WriteLine($"Person {person.FullName} now has {numberOfCats} cats.");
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

## Declaring with attributes

If you would rather see the calculation next to the property, **declare it on the entity** with `[AutoCompute]`:

```csharp
public class Person
{
    public int Id { get; set; }
    public ICollection<Pet> Pets { get; set; } = [];

    [AutoCompute(FromMember = nameof(CalculateNumberOfCats))]
    public int NumberOfCats { get; protected set; }

    private static readonly Expression<Func<Person, int>> CalculateNumberOfCats =
        p => p.Pets.Count(pet => pet.Type == PetType.Cat);
}
```

The property is a regular column, updated on `SaveChanges` like one declared with `ComputedProperty`. Reading it returns the stored value (see [Recompute on Access](#recompute-on-access) to recalculate on read).

- `FromMember` names a field, property or parameterless method of the entity, or of `FromType` when given.
- A `static Expression<Func<TEntity, TValue>>` member works out of the box. To write the calculation as a normal method or property, use one of the [integrations](#integrations) below.
- If the fluent API also declares the property, the fluent API wins.
- Mistakes (no such member, a member nothing turns into an expression, wrong type) fail when the model is built, naming the property.

### Integrations

Auto Compute needs the calculation as an *expression*, to know what it depends on. These integrations let you write a normal C# method or property instead: their source generator turns it into an expression at compile time. They also work inside fluent expressions, like `ComputedProperty(e => e.Total, e => e.CalculateTotal())`.

**[ExpressiveSharp](https://github.com/EFNext/ExpressiveSharp)**

```
dotnet add package LLL.AutoCompute.ExpressiveSharp
```

```csharp
dbContextOptions.UseAutoCompute(c => c.AddExpressiveSharp());
```

```csharp
[AutoCompute(FromMember = nameof(CalculateNumberOfCats))]
public int NumberOfCats { get; protected set; }

[Expressive]
private int CalculateNumberOfCats() => Pets.Count(pet => pet.Type == PetType.Cat);
```

The member can be an instance method or property of any visibility, and a `virtual` member is computed with the override of each entity's type.

**[Projectables](https://github.com/EFNext/EntityFrameworkCore.Projectables)**

```
dotnet add package LLL.AutoCompute.Projectables
```

```csharp
dbContextOptions.UseAutoCompute(c => c.AddProjectables());
```

```csharp
[AutoCompute(FromMember = nameof(CalculateNumberOfCats))]
public int NumberOfCats { get; protected set; }

[Projectable]
private int CalculateNumberOfCats() => Pets.Count(pet => pet.Type == PetType.Cat);
```

Within what Projectables supports: a `[Projectable]` member that another `[Projectable]` member calls cannot be `private`, because the code it generates lives in another class. A `virtual` member is expanded with the implementation of the declared type, not of an override.

**Something else?** Implement `IExpressionResolver` for the attribute, and an expression modifier for fluent expressions (see [Customizing expressions](#customizing-expressions)), and register them in `UseAutoCompute(c => ...)`, as the packages above do.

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

1. **Install the package:**
   ```
   dotnet add package LLL.AutoCompute.EFCore.Explorer
   ```

2. **Register services and map the endpoints:**
   ```csharp
   services.AddAutoComputeExplorer();
   app.MapAutoComputeExplorer<YourDbContext>("/auto-compute-explorer");
   ```

3. **Open** `/auto-compute-explorer` in your browser.

**What's included**

- **Entity Catalog**: all entities, with links to their schema and data.
- **Schema Inspector**: properties (with type, PK, shadow flags), navigations, methods and observers of each entity. Computed members show their LINQ expression and everything they depend on.
- **Data Browser**: paginated table with column selection, text search, per-column sorting, filters (=, >=, <=, >, <), and a filter for inconsistent rows by date range.
- **Entity Detail View**: one entity with all its property, computed and method values; fix one or all of its computed members.
- **Consistency Dashboard**: check any computed member (optionally since a date), see consistent, inconsistent and total counts, and fix inconsistencies in bulk.
- **Computed Members & Observers List**: all computed members and observers across entities, with their dependencies and consistency status.
- **Entity Context Graph**: interactive diagram (React Flow + dagre) of how changes propagate through entity relationships. Exportable as PNG/SVG.

You can choose which methods appear in the schema with `MethodFilter`. The default already includes only public, non-static, parameterless, non-special methods:

```csharp
services.AddAutoComputeExplorer(options =>
{
    options.MethodFilter = m =>
        m.IsPublic
        && !m.IsStatic
        && m.GetParameters().Length == 0
        && !m.IsSpecialName;
});
```

## Customizing expressions

To rewrite parts of the expressions Auto Compute processes, add an expression modifier with `ConfigureAnalyzer`:

```csharp
dbContextOptions.UseAutoCompute(c => c.ConfigureAnalyzer((services, analyzer) =>
    analyzer.AddExpressionModifier(new MyExpressionVisitor().Visit)));
```

It receives the services of the context. `AddDatabaseExpressionModifier` rewrites only the expressions translated to SQL, by the consistency checks and the migration backfill. The configuration runs when the model is built, and EF Core caches the model per context type, so contexts of the same type must configure Auto Compute the same way.

## Experimental

> **⚠️ Experimental:** These features are under active development. Their API and behavior may change in future releases.

### Recompute on Access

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
   public class Person
   {
       public virtual int Id { get; set; }
       public virtual int NumberOfCats { get; protected set; } // Computed property: virtual getter
       public virtual ICollection<Pet> Pets { get; set; } = new ObservableCollection<Pet>();
   }
   ```

```csharp
var person = dbContext.People.Include(p => p.Pets).First();
person.Pets.Add(dbContext.CreateProxy<Pet>()); // New entities: CreateProxy, not new

person.NumberOfCats; // Recalculated during the get, before SaveChanges
```

**Requirements:**
- Members a computed depends on need a `virtual` getter, and a `virtual` setter when they have one. The model is checked when the first proxy is created, and the error lists what to fix.
- Collections a computed depends on must implement `INotifyCollectionChanged` (like `ObservableCollection<T>`). Otherwise an error is logged and changes to that collection will not mark the computed as stale.
- With `UseChangeTrackingProxies()`, use `HasChangeTrackingStrategy(ChangeTrackingStrategy.ChangingAndChangedNotificationsWithOriginalValues)`, because Auto Compute reads original values.
- Entities created with `new` still have their computeds updated on `SaveChanges`, but are not recalculated on access.

### Migration Backfill

When a computed property is added or its expression changes, the rows that already exist need the new value. Auto Compute can **write the UPDATE SQL for you** in your EF Core migrations. It is off by default; to opt in:

```csharp
dbContextOptions.UseAutoCompute(c => c.EnableBackfillInMigrations());
```

```csharp
// Change a computed expression:
builder.Property(e => e.Total)
    .AutoCompute(e => e.Price * e.Quantity + e.Tax); // was: e.Price * e.Quantity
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
