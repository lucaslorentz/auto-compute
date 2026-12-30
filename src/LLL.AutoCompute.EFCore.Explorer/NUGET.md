# LLL.AutoCompute.EFCore.Explorer

A web dashboard for [Auto Compute](https://www.nuget.org/packages/LLL.AutoCompute.EFCore): browse your entities and their data, check that stored computed values are correct, fix stale ones and see how changes travel through your model.

```csharp
using LLL.AutoCompute.EFCore.Explorer;

services.AddAutoComputeExplorer();
app.MapAutoComputeExplorer<YourDbContext>("/auto-compute-explorer")
    .RequireAuthorization(); // it reads every record and can change them
```

The Explorer has no authentication of its own: require authorization, as above, or map it only in development.

[Documentation and source on GitHub](https://github.com/lucaslorentz/auto-compute/tree/main/src/LLL.AutoCompute.EFCore.Explorer#readme)
