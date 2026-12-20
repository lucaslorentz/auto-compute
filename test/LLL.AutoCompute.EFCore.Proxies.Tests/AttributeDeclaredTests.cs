using System.Collections.ObjectModel;
using System.Linq.Expressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Proxies;

namespace LLL.AutoCompute.EFCore.Proxies.Tests;

public class DeclaredAuthor
{
    private static readonly Expression<Func<DeclaredAuthor, int>> CalculateBookCount = a => a.Books.Count;

    public virtual int Id { get; set; }

    [AutoCompute(FromMember = nameof(CalculateBookCount))]
    public virtual int BookCount { get; protected set; }

    public virtual ICollection<DeclaredBook> Books { get; set; } = new ObservableCollection<DeclaredBook>();
}

public class DeclaredBook
{
    public virtual int Id { get; set; }
    public virtual int AuthorId { get; set; }
    public virtual DeclaredAuthor? Author { get; set; }
}

public class ChangeTrackingDeclaredContext(DbContextOptions options) : DeclaredContext(options, changeTracking: true);

public class DeclaredContext(DbContextOptions options, bool changeTracking) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (changeTracking)
            modelBuilder.HasChangeTrackingStrategy(ChangeTrackingStrategy.ChangingAndChangedNotificationsWithOriginalValues);

        modelBuilder.Entity<DeclaredBook>().Property(b => b.Id).ValueGeneratedNever();
        var author = modelBuilder.Entity<DeclaredAuthor>();
        author.Property(a => a.Id).ValueGeneratedNever();
        author.HasMany(a => a.Books).WithOne(b => b.Author).HasForeignKey(b => b.AuthorId);
    }
}

/// <summary>A computed declared with the attribute behaves like one declared with the fluent API, proxies included.</summary>
public class AttributeDeclaredTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public async Task InitializeAsync() => await _connection.OpenAsync();

    public async Task DisposeAsync() => await _connection.DisposeAsync();

    private DeclaredContext CreateContext(ProxyMode mode, bool autoComputeProxies)
    {
        var builder = new DbContextOptionsBuilder().UseSqlite(_connection).UseAutoCompute();
        if (mode is ProxyMode.LazyLoading or ProxyMode.Both)
            builder.UseLazyLoadingProxies();
        if (mode is ProxyMode.ChangeTracking or ProxyMode.Both)
            builder.UseChangeTrackingProxies();
        if (autoComputeProxies)
            builder.UseAutoComputeProxies();

        return mode is ProxyMode.ChangeTracking or ProxyMode.Both
            ? new ChangeTrackingDeclaredContext(builder.Options)
            : new DeclaredContext(builder.Options, changeTracking: false);
    }

    private async Task<DeclaredContext> CreateContextWithAuthor(ProxyMode mode, bool autoComputeProxies)
    {
        await using (var seed = CreateContext(mode, autoComputeProxies))
        {
            await seed.Database.EnsureCreatedAsync();
            var author = seed.CreateProxy<DeclaredAuthor>(a => a.Id = 1);
            author.Books.Add(seed.CreateProxy<DeclaredBook>(b => b.Id = 1));
            author.Books.Add(seed.CreateProxy<DeclaredBook>(b => b.Id = 2));
            seed.Add(author);
            await seed.SaveChangesAsync();
        }

        return CreateContext(mode, autoComputeProxies);
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task StoredOnSave_AndRecomputedOnAccessWithTheProxy(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode, autoComputeProxies: true);
        var author = context.Set<DeclaredAuthor>().Include(a => a.Books).Single();
        author.BookCount.Should().Be(2);

        author.Books.Add(context.CreateProxy<DeclaredBook>(b => b.Id = 3));

        author.BookCount.Should().Be(3);
        await context.SaveChangesAsync();
        await using var fresh = CreateContext(mode, autoComputeProxies: false);
        fresh.Set<DeclaredAuthor>().AsNoTracking().Single().BookCount.Should().Be(3);
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task WithoutTheProxy_ReadsTheStoredValueUntilSaving(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode, autoComputeProxies: false);
        var author = context.Set<DeclaredAuthor>().Include(a => a.Books).Single();

        author.Books.Add(context.CreateProxy<DeclaredBook>(b => b.Id = 3));

        author.BookCount.Should().Be(2);
        await context.SaveChangesAsync();
        author.BookCount.Should().Be(3);
    }
}
