using LLL.AutoCompute.EFCore.Proxies.Internal;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LLL.AutoCompute.EFCore.Proxies.Tests;

public sealed class LifetimeTests : IDisposable
{
    private readonly SqliteConnection _connection = Sqlite.Open();

    public void Dispose() => _connection.Dispose();

    public class Shelf
    {
        public virtual int Id { get; set; }
        public virtual int Count { get; protected set; }
        public virtual ICollection<Item> Items { get; set; } = new System.Collections.ObjectModel.ObservableCollection<Item>();
    }

    public class Item
    {
        public virtual int Id { get; set; }
    }

    private class Context(DbContextOptions<Context> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<Shelf>().ComputedProperty(s => s.Count, s => s.Items.Count);
    }

    public class Guarded
    {
        public virtual int Id { get; set; }
        public virtual int Pages { get; internal set; }
        public virtual int Double { get; protected set; }
    }

    private class GuardedContext(DbContextOptions<GuardedContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<Guarded>().ComputedProperty(g => g.Double, g => g.Pages * 2);
    }

    private DbContextOptions<T> Options<T>() where T : DbContext
        => (DbContextOptions<T>)new DbContextOptionsBuilder<T>()
            .UseSqlite(_connection)
            .UseLazyLoadingProxies()
            .UseAutoCompute()
            .UseAutoComputeProxies()
            .Options;

    [Fact]
    public async Task A_pooled_context_forgets_what_it_watched_and_what_was_stale()
    {
        var factory = new Microsoft.EntityFrameworkCore.Infrastructure.PooledDbContextFactory<Context>(Options<Context>(), poolSize: 1);
        WeakReference collection;
        using (var first = factory.CreateDbContext())
        {
            await first.Database.EnsureCreatedAsync();
            collection = WatchNewShelf(first);
        }

        using var second = factory.CreateDbContext();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        collection.IsAlive.Should().BeFalse();
    }

    private static WeakReference WatchNewShelf(Context context)
    {
        var shelf = context.CreateProxy<Shelf>();
        context.Add(shelf);
        context.SaveChanges();
        _ = shelf.Items.Count;
        shelf.Items.Add(context.CreateProxy<Item>());
        return new WeakReference(shelf.Items);
    }

    [Fact]
    public async Task A_setter_the_proxy_cannot_reach_is_refused()
    {
        using var context = new GuardedContext(Options<GuardedContext>());
        await context.Database.EnsureCreatedAsync();

        var create = () => context.CreateProxy<Guarded>();

        create.Should().Throw<InvalidOperationException>().WithMessage("*Pages*setter*");
    }
}
