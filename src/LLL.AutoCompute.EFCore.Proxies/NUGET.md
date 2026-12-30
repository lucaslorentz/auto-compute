# LLL.AutoCompute.EFCore.Proxies

Recompute on access for [Auto Compute](https://www.nuget.org/packages/LLL.AutoCompute.EFCore): a stale computed value is recalculated when you read it, before saving. It works through EF Core's entity proxies and is **experimental**.

```csharp
dbContextOptions
    .UseLazyLoadingProxies()
    .UseAutoCompute()
    .UseAutoComputeProxies();
```

[Documentation and source on GitHub](https://github.com/lucaslorentz/auto-compute#readme)
