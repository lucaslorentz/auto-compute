using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests;

public class PagedItem
{
    public virtual int Id { get; set; }
    public virtual string Name { get; set; } = "";
    public virtual DateTime Date { get; set; }
    public virtual string? Label { get; protected set; }
}

public class PagedLine
{
    public virtual int OrderId { get; set; }
    public virtual string Number { get; set; } = "";
    public virtual int Qty { get; set; }
    public virtual int Total { get; protected set; }
}

public class PagedOrder
{
    public virtual int Id { get; set; }
    public virtual ICollection<PagedOrderItem> Items { get; set; } = [];
    public virtual int Total { get; protected set; }
}

public class PagedOrderItem
{
    public virtual int Id { get; set; }
    public virtual PagedOrder Order { get; set; } = null!;
    public virtual int Price { get; set; }
}

// Its key only exists in the model
public class PagedShadowKey
{
    public virtual int Qty { get; set; }
    public virtual int Total { get; protected set; }
}

public enum PagedCode { A, B, C, D, E }

public class PagedEnumKey
{
    public virtual PagedCode Id { get; set; }
    public virtual int Qty { get; set; }
    public virtual int Total { get; protected set; }
}

public record struct PagedStrongId(int Value);

public class PagedStrongKey
{
    public virtual PagedStrongId Id { get; set; }
    public virtual int Qty { get; set; }
    public virtual int Total { get; protected set; }
}

public class PagedSource
{
    public virtual int Id { get; set; }
    public virtual ICollection<PagedSourceValue> Values { get; set; } = [];
    public virtual ICollection<PagedCopy> Copies { get; protected set; } = [];
}

public class PagedSourceValue
{
    public virtual int Id { get; set; }
    public virtual PagedSource? Source { get; set; }
    public virtual int Value { get; set; }
}

public class PagedCopy
{
    public virtual int Id { get; set; }
    public virtual int Value { get; set; }
}

class PagingDbContext(DbContextOptions options) : DbContext(options), ITestDbContext
{
    public static readonly DateTime Start = new(2026, 1, 1);
    public const int ItemCount = 250;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var item = modelBuilder.Entity<PagedItem>();
        item.ComputedProperty(i => i.Label, i => "L:" + i.Name);
        item.ConsistencyFilter((i, since) => i.Date >= since);

        var line = modelBuilder.Entity<PagedLine>();
        line.HasKey(l => new { l.OrderId, l.Number });
        line.ComputedProperty(l => l.Total, l => l.Qty * 2);

        modelBuilder.Entity<PagedOrder>().ComputedProperty(o => o.Total, o => o.Items.Sum(i => i.Price));
        modelBuilder.Entity<PagedOrderItem>();

        var shadow = modelBuilder.Entity<PagedShadowKey>();
        shadow.Property<int>("Id");
        shadow.HasKey("Id");
        shadow.ComputedProperty(e => e.Total, e => e.Qty * 2);

        var coded = modelBuilder.Entity<PagedEnumKey>();
        coded.Property(e => e.Id).ValueGeneratedNever();
        coded.ComputedProperty(e => e.Total, e => e.Qty * 2);

        var strong = modelBuilder.Entity<PagedStrongKey>();
        strong.Property(e => e.Id).HasConversion(id => id.Value, value => new PagedStrongId(value)).ValueGeneratedNever();
        strong.ComputedProperty(e => e.Total, e => e.Qty * 2);

        modelBuilder.Entity<PagedSource>().ComputedNavigation(
            s => s.Copies,
            s => s.Values.Select(v => new PagedCopy { Value = v.Value }).ToList(),
            configure: c => c.ReuseItemsByKey(x => new { x.Value }));
    }

    public void SeedData()
    {
        for (var i = 1; i <= ItemCount; i++)
            Add(new PagedItem { Name = $"n{i}", Date = Start.AddDays(i) });

        for (var order = 1; order <= 3; order++)
            for (var n = 1; n <= 40; n++)
                Add(new PagedLine { OrderId = order, Number = $"N{n:00}", Qty = n });

        for (var i = 1; i <= 5; i++)
        {
            Add(new PagedOrder { Items = { new PagedOrderItem { Price = i }, new PagedOrderItem { Price = 10 } } });
            Add(new PagedShadowKey { Qty = i });
            Add(new PagedEnumKey { Id = (PagedCode)(i - 1), Qty = i });
            Add(new PagedStrongKey { Id = new PagedStrongId(i), Qty = i });
            Add(new PagedSource { Values = { new PagedSourceValue { Value = i } } });
        }
    }
}
