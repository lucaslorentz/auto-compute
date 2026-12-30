# LLL.AutoCompute.EFCore.Explorer

A **web dashboard** to see what [Auto Compute](../../README.md) is doing in your app: browse entities, check that stored values are correct, fix stale ones, and see how changes travel through your model.

## Setup

1. **Install the package:**
   ```
   dotnet add package LLL.AutoCompute.EFCore.Explorer
   ```

2. **Register services and map the endpoints:**
   ```csharp
   using LLL.AutoCompute.EFCore.Explorer;

   services.AddAutoComputeExplorer();
   app.MapAutoComputeExplorer<YourDbContext>("/auto-compute-explorer")
       .RequireAuthorization(); // it reads every record and can change them
   ```

   The Explorer's routes show up in your app's OpenAPI document. To leave them out, chain `.ExcludeFromDescription()` too.

   > **⚠️ Protect it.** The Explorer has no authentication of its own: whoever reaches it can read every record, run the methods of your entities it is allowed to and save recalculated values. Require authorization, as above, or map it only in development.

3. **Open** `/auto-compute-explorer` in your browser.

## What's included

- **Entity Catalog**: all entities, with links to their schema and data.
- **Schema Inspector**: properties (with type, PK, shadow flags), navigations, methods and observers of each entity. Computed members show their LINQ expression and everything they depend on.
- **Data Browser**: paginated table with column selection, text search, per-column sorting, filters (=, >=, <=, >, <), and a filter for inconsistent rows by date range.
- **Entity Detail View**: one entity with all its property, computed and method values; fix one or all of its computed members.
- **Consistency Dashboard**: check any computed member (optionally since a date), see consistent, inconsistent and total counts, and fix inconsistencies in bulk.
- **Computed Members & Observers List**: all computed members and observers across entities, with their dependencies and consistency status.
- **Entity Context Graph**: interactive diagram (React Flow + dagre) of how changes propagate through entity relationships.
- **Data Explorer**: a canvas to walk the data: add records and lists, follow their relationships, and see which computed values are wrong.

## Options

The Explorer shows, and runs when asked to, only `ToString()` and the methods an expression resolver knows the body of, such as `[Expressive]` or `[Projectable]` ones: those just calculate a value. Choose others with `MethodFilter`, which replaces that rule:

```csharp
services.AddAutoComputeExplorer(options =>
{
    options.MethodFilter = m => m.Name is "ToString" or "GetDisplayName";
});
```
