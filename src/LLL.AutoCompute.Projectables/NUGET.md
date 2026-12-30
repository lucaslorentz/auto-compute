# LLL.AutoCompute.Projectables

[Projectables](https://www.nuget.org/packages/EntityFrameworkCore.Projectables) integration for [Auto Compute](https://www.nuget.org/packages/LLL.AutoCompute.EFCore): write a calculation as a normal method marked `[Projectable]`, instead of as a static expression.

```csharp
dbContextOptions.UseAutoCompute(c => c.AddProjectables());
```

```csharp
public class Cart
{
    [AutoCompute(FromMember = nameof(CalculateTotal))]
    public decimal Total { get; protected set; }

    [Projectable]
    decimal CalculateTotal() => Items.Sum(i => i.Quantity * i.Product.Price);
}
```

Or with the fluent API, where the method cannot be private:

```csharp
public class Cart
{
    public decimal Total { get; protected set; }

    [Projectable]
    public decimal CalculateTotal() => Items.Sum(i => i.Quantity * i.Product.Price);
}

modelBuilder.Entity<Cart>().ComputedProperty(
    c => c.Total,
    c => c.CalculateTotal());
```

[Documentation and source on GitHub](https://github.com/lucaslorentz/auto-compute#readme)
