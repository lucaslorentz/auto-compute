# ⚡ EF Core Auto Compute ![CI](https://github.com/lucaslorentz/auto-compute/workflows/CI/badge.svg) [![NuGet](https://img.shields.io/nuget/v/LLL.AutoCompute.EFCore.svg)](https://www.nuget.org/packages/LLL.AutoCompute.EFCore) [![Coverage Status](https://coveralls.io/repos/github/lucaslorentz/auto-compute/badge.svg?branch=main)](https://coveralls.io/github/lucaslorentz/auto-compute)

**Persisted computed properties for EF Core that keep themselves up to date.**

Counters, totals and aggregates are the first thing you denormalize when queries get slow, and the first thing that drifts out of sync. Declare the calculation once; Auto Compute finds what changed and updates the stored values in the same `SaveChanges`.

[Quickstart](#quickstart) · [Features](#features) · [Declaring with attributes](#declaring-with-attributes) · [How it works](#how-it-works) · [Explorer UI](#explorer-ui) · [Experimental](#experimental) · [Packages](#packages)

---

## See it in action

**Without Auto Compute**, every place that touches the pets has to remember to update the counter: on add, on remove, on a pet changing type, on moving a pet to another person...

```csharp
person.Pets.Add(pet);
person.NumberOfCats = person.Pets.Count(p => p.Type == PetType.Cat); // ...and everywhere else
```

**With Auto Compute**, you declare it once:

```csharp
modelBuilder.Entity<Person>().ComputedProperty(
    p => p.NumberOfCats,                                   // stored property
    p => p.Pets.Count(pet => pet.Type == PetType.Cat));    // how to calculate it
```

and just change your data:

```csharp
person.Pets.Add(new Pet { Type = PetType.Cat });
dbContext.SaveChanges(); // NumberOfCats is recalculated and saved together
```

Or declare it on the entity, with the [ExpressiveSharp integration](#integrations):

```csharp
[AutoCompute(FromMember = nameof(CalculateNumberOfCats))]
public int NumberOfCats { get; protected set; }

[Expressive]
private int CalculateNumberOfCats() => Pets.Count(pet => pet.Type == PetType.Cat);
```

The value is a regular column, so you can filter and sort by it without joins or calculations at query time:

```csharp
var catPeople = await dbContext.People
    .Where(p => p.NumberOfCats > 2)
    .OrderByDescending(p => p.NumberOfCats)
    .ToListAsync(); // uses the stored column
```

## Quickstart

1. **Install the package:**
   ```
   dotnet add package LLL.AutoCompute.EFCore
   ```

2. **Enable Auto Compute:**
   ```csharp
   dbContextOptions.UseAutoCompute();
   ```

3. **Map a computed property:**
   ```csharp
   modelBuilder.Entity<Person>().ComputedProperty(
       p => p.NumberOfCats,
       p => p.Pets.Count(pet => pet.Type == PetType.Cat));
   ```

**Done!** Computed properties now update automatically during `dbContext.SaveChanges()`. Prefer declaring them on the entity? See [Declaring with attributes](#declaring-with-attributes).

Supports **.NET 10 and 11** with **EF Core 10 and 11**.

## Why Auto Compute?

Denormalizing is a **powerful performance optimization**: you trade a little work when writing for much cheaper reads. The hard part is keeping the copies correct, and that is what Auto Compute takes over.

- 🚀 **Faster reads**  
  Persist derived data once, then filter, sort and page on a plain column instead of joining and calculating at query time.
- 🔄 **Always consistent**  
  Values are recalculated when anything they depend on changes, including related entities, in the same `SaveChanges`.
- 💡 **One definition**  
  The calculation lives in one place, instead of update logic scattered through your code.

**How it compares**

- **Manual updates** (like the snippet above) work until one code path forgets. Auto Compute derives what to update from the expression.
- **Database computed columns** are usually limited to values of the same row, while Auto Compute follows relationships.
- **Triggers and views** put the logic in the database, in another language, outside your model and migrations.

## Features

### 🔧 Computed Properties
**Automatically recalculate** properties when their dependencies change.  
*Ideal for aggregations like counts, sums, or any expression over the entity and its relationships.*

```csharp
modelBuilder.Entity<Person>().ComputedProperty(
   p => p.NumberOfCats, // Property to map
   p => p.Pets.Count(pet => pet.Type == PetType.Cat)); // Computed expression
```

Adding a cat, removing one, or changing the type of a pet updates `NumberOfCats` on the next `SaveChanges`.

### ⚡ Incremental Updates
**Update values without loading entire collections.**  
*Perfect for large collections.*

```csharp
modelBuilder.Entity<Post>().ComputedProperty(
   p => p.LikeCount, // Property to map
   p => p.Interactions.Count(i => i.Type == InteractionType.Like), // Computed expression
   c => c.NumberIncremental()); // Change calculation
```

```csharp
dbContext.Interactions.Add(new Interaction { Post = post, Type = InteractionType.Like });
dbContext.SaveChanges(); // LikeCount is incremented, without loading the other interactions
```

### 🔗 Computed Navigations
**Keep related entities in sync** with an expression.  
*Great for cloning relationships or maintaining derived collections.*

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
**React to changes** with callbacks.  
*Notify users, log, or trigger workflows when a value changes.*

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

### 🕒 Deferred Updates for Unloaded Entities
**Keep `SaveChanges` fast** when a small change may affect many records.  
*For example, changing a product price or a shipping rule can impact thousands of orders.*

```csharp
modelBuilder.Entity<Order>()
    .Navigation(o => o.Items)
    .SetChangePropagationTarget(ChangePropagationTarget.LoadedEntities);
```

Entities already loaded in the current `DbContext` are updated during `SaveChanges`; the others are left for you to process later, for example with a queue. What the user is editing stays consistent right away, without a large synchronous fan-out.

## Declaring with attributes

Instead of the fluent API, **declare the computation next to the property** with `[AutoCompute]`:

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

The property is a regular mapped column, updated during `SaveChanges` like one declared with `ComputedProperty`, and reading it returns the stored value (see [Recompute on Access](#recompute-on-access) to recalculate it when it is accessed).

- `FromMember` names a field, property or parameterless method of the entity, or of `FromType` when given.
- A `static Expression<Func<TEntity, TValue>>` member works out of the box. To write the calculation as a regular method or property instead, use one of the [integrations](#integrations) below, which turn it into an expression.
- If the fluent API also declares the property, the fluent API wins.
- Mistakes (no such member, a member nothing turns into an expression, wrong type) fail when the model is built, naming the property.

### Integrations

Auto Compute needs the calculation as an expression tree, to know what it depends on. These integrations let you write it as a regular C# method or property, which their source generator converts to an expression at compile time. Each one also expands calls to those members in expressions declared with the fluent API, like `ComputedProperty(e => e.Total, e => e.CalculateTotal())`.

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
public int CalculateNumberOfCats() => Pets.Count(pet => pet.Type == PetType.Cat);
```

Within what Projectables supports: its generated code lives in another class, so a `[Projectable]` member called from another one cannot be `private`, and a `virtual` member is expanded with the implementation of the declared type, not of an override.

**Your own**: implement `IExpressionResolver` for the attribute and an expression modifier for fluent expressions (see [Customizing expressions](#customizing-expressions)), and register them in `UseAutoCompute(c => ...)`, as the packages above do.

## Customizing expressions

`ConfigureAnalyzer` gives access to the analyzer that processes every computed expression, for example to rewrite parts of them with expression modifiers. It receives the services of the context, so it can adapt to the database provider:

```csharp
dbContextOptions.UseAutoCompute(c => c.ConfigureAnalyzer((services, analyzer) =>
{
    analyzer.AddExpressionModifier(new MyExpressionVisitor().Visit);

    if (services.GetRequiredService<IDatabaseProvider>().Name == "Npgsql.EntityFrameworkCore.PostgreSQL")
        analyzer.AddDatabaseExpressionModifier(new MyPostgresVisitor().Visit);
}));
```

`AddExpressionModifier` rewrites every computed expression before it is analyzed. `AddDatabaseExpressionModifier` also applies when an expression is translated to SQL, by the consistency checks and the migration backfill.

The configuration runs when the model is built, and EF Core caches the model per context type: contexts of the same type must configure Auto Compute the same way.

## How it works

**Auto Compute** analyzes each computed expression and tracks all the data it references. When any of that data changes, it follows the inverse navigations to find the affected entities and updates their computed values, during the same `SaveChanges`.

```mermaid
flowchart LR
    E[Computed expression] --> G[Dependency graph]
    S[SaveChanges] --> D[Detect changes]
    D --> T[Traverse inverse navigations]
    G --> T
    T --> A[Affected entities]
    A --> R[Recalculate or increment]
    R --> P[Persist in the same SaveChanges]
```

A more detailed diagram is [available here](https://excalidraw.com/#json=fZqhU0GKni812toTdr2vZ,qkLdmgG9sw7w_24fgY9VOw).

## Explorer UI

A **web-based dashboard** for inspecting your Auto Compute setup at runtime: browse entity schemas, check consistency, fix stale data, and visualize how changes propagate.

1. **Install the package:**
   ```
   dotnet add package LLL.AutoCompute.EFCore.Explorer
   ```

2. **Register services and map the endpoints:**
   ```csharp
   services.AddAutoComputeExplorer();
   app.MapAutoComputeExplorer<YourDbContext>("/auto-compute-explorer");
   ```

3. **Navigate to** `/auto-compute-explorer` in your browser.

**What's included**

- **Entity Catalog**: lists all entities with links to their schema and data.
- **Schema Inspector**: properties (with type, PK, shadow flags), navigations, methods and observers of each entity. Computed members show their LINQ expression and full dependency chain.
- **Data Browser**: paginated table with column selection, text search, per-column sorting, filters (=, >=, <=, >, <), and inconsistency filtering by date range.
- **Entity Detail View**: a single entity with all its property, computed and method values; fix one or all of its computed members.
- **Consistency Dashboard**: check the consistency of any computed member (optionally since a date), see consistent/inconsistent/total counts, and fix inconsistencies in bulk.
- **Computed Members & Observers List**: all computed members and observers across entities, with their dependencies and consistency status.
- **Entity Context Graph**: interactive diagram (React Flow + dagre) showing how changes propagate through entity relationships. Exportable as PNG/SVG.

You can customize which methods appear in the schema with `MethodFilter`. The default already includes only public, non-static, parameterless, non-special methods:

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

## Experimental

> **⚠️ Experimental:** These features are under active development. Their API and behavior may change in future releases.

### Recompute on Access

Computed properties are normally recalculated on `SaveChanges`, so reading one after changing its dependencies returns the old value until you save. With **`LLL.AutoCompute.EFCore.Proxies`**, a stale computed property is **recalculated when you access it**. It works through EF Core's entity proxies and only recalculates what changed.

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

When a computed property is added or its expression changes, existing rows need to be updated. Auto Compute can **generate the UPDATE SQL** in your EF Core migrations. It is disabled by default; to opt in:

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

- Expressions that reference **navigation properties** (e.g., `e.Order.Price`) may not be translatable by `ExecuteUpdate`. In those cases, a comment is generated and you need to write the UPDATE SQL yourself.
- The database must be **running** during `dotnet ef migrations add`, since the SQL is captured through an interceptor.

## Packages

| Package | What it is for |
|---|---|
| [`LLL.AutoCompute.EFCore`](https://www.nuget.org/packages/LLL.AutoCompute.EFCore) | The library: computed properties, navigations and observers for EF Core. Start here. |
| [`LLL.AutoCompute.EFCore.Explorer`](https://www.nuget.org/packages/LLL.AutoCompute.EFCore.Explorer) | The [Explorer UI](#explorer-ui). |
| [`LLL.AutoCompute.EFCore.Proxies`](https://www.nuget.org/packages/LLL.AutoCompute.EFCore.Proxies) | [Recompute on Access](#recompute-on-access) (experimental), through EF Core entity proxies. |
| [`LLL.AutoCompute.ExpressiveSharp`](https://www.nuget.org/packages/LLL.AutoCompute.ExpressiveSharp) | [ExpressiveSharp integration](#integrations): `[Expressive]` members in `[AutoCompute]` and fluent expressions. |
| [`LLL.AutoCompute.Projectables`](https://www.nuget.org/packages/LLL.AutoCompute.Projectables) | [Projectables integration](#integrations): `[Projectable]` members in `[AutoCompute]` and fluent expressions. |

## Roadmap

- [x] Computed properties, collections and references
- [x] Incremental computed properties
   - [x] Incremental calculation
   - [x] Load all navigation items to evaluate Linq All/Any/Contains
   - [x] Load necessary navigation items to evaluate Linq Distinct
- [x] Computed observers
- [x] Methods to query inconsistent entities
- [x] Methods to fix inconsistent entities
- [x] Web-based UI for schema introspection, consistency check and fix
- [x] Automatic migration backfill SQL generation
- [x] Declarative computed properties with `[AutoCompute]`, with ExpressiveSharp and Projectables integrations
- [x] Recompute on access through entity proxies (experimental)
- [ ] Async queue-based update for hot computed properties
  - [ ] Throttled update - Update X seconds after the first change
  - [ ] Debounced update - Update X seconds after the last change
- [ ] Periodic consistency check and fixes

## Contributing

```bash
dotnet build
dotnet test
```

The projects target .NET 10 and 11. See [AGENTS.md](AGENTS.md) for the conventions.

## License

MIT licensed. See [LICENSE](LICENSE) for details.
