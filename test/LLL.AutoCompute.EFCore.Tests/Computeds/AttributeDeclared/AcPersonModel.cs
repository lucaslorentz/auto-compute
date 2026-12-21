using System.Collections.ObjectModel;
using System.Linq.Expressions;
using ExpressiveSharp;
using LLL.AutoCompute.ExpressiveSharp;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LLL.AutoCompute.EFCore.Tests.Computeds.AttributeDeclared;

// Every mapped member is virtual and collections notify, so the same model works with
// no proxies, lazy-loading proxies and change-tracking proxies.
public class AcPerson
{
    public virtual int Id { get; set; }
    public virtual string Name { get; set; } = "";
    public virtual ObservableCollection<AcPet> Pets { get; set; } = [];

    // Instance [Expressive] member (private on purpose).
    [AutoCompute(FromMember = nameof(CalculateNumberOfCats))]
    public virtual int NumberOfCats { get; protected set; }

    [Expressive]
    private int CalculateNumberOfCats() => Pets.Count(p => p.IsCat);

    // Expression property flavour.
    [AutoCompute(FromMember = nameof(CalculateNameLength))]
    public virtual int NameLength { get; protected set; }

    [Expressive]
    private int CalculateNameLength => Name.Length;

    // Static expression flavour: no ExpressiveSharp involved.
    [AutoCompute(FromMember = nameof(CalculateDescription))]
    public virtual string Description { get; protected set; } = "";

    private static Expression<Func<AcPerson, string>> CalculateDescription
        => p => p.Name + ":" + p.Pets.Count();

    // Computed from another computed: reads the stored value of NumberOfCats.
    [AutoCompute(FromMember = nameof(CalculateDoubleCats))]
    public virtual int DoubleCats { get; protected set; }

    [Expressive]
    private int CalculateDoubleCats() => NumberOfCats * 2;
}

public class AcPet
{
    public virtual int Id { get; set; }
    public virtual bool IsCat { get; set; }
    public virtual int? OwnerId { get; set; }
    public virtual AcPerson? Owner { get; set; }
}

public enum ProxyMode { None, LazyLoading, ChangeTracking }

public class AcContext(DbContextOptions<AcContext> options, ProxyMode mode) : DbContext(options)
{
    public ProxyMode Mode { get; } = mode;

    public DbSet<AcPerson> People => Set<AcPerson>();
    public DbSet<AcPet> Pets => Set<AcPet>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AcPerson>().HasMany(p => p.Pets).WithOne(p => p.Owner).HasForeignKey(p => p.OwnerId);
        if (Mode == ProxyMode.ChangeTracking)
            modelBuilder.HasChangeTrackingStrategy(ChangeTrackingStrategy.ChangingAndChangedNotificationsWithOriginalValues);
    }
}

public sealed class AcDatabase : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    public ProxyMode Mode { get; }

    private AcDatabase(SqliteConnection connection, ProxyMode mode)
    {
        _connection = connection;
        Mode = mode;
    }

    public static async Task<AcDatabase> Create(ProxyMode mode, Action<AcContext>? seed = null)
    {
        var connection = await TestDb.Open();
        var database = new AcDatabase(connection, mode);
        await using (var context = database.NewContext())
        {
            await context.Database.EnsureCreatedAsync();
            if (seed is not null)
            {
                seed(context);
                await context.SaveChangesAsync();
            }
        }
        return database;
    }

    public AcContext NewContext()
    {
        var builder = new DbContextOptionsBuilder<AcContext>();
        builder.UseSqlite(_connection).UseAutoCompute(AcOptions.Configure);
        switch (Mode)
        {
            case ProxyMode.LazyLoading:
                builder.UseLazyLoadingProxies();
                break;
            case ProxyMode.ChangeTracking:
                builder.UseChangeTrackingProxies();
                break;
        }
        builder.ReplaceService<IModelCacheKeyFactory, ModeModelCacheKeyFactory>();
        return new AcContext(builder.Options, Mode);
    }

    /// <summary>Creates an entity the way the current mode requires (proxy when change tracking needs one).</summary>
    public T New<T>(AcContext context) where T : class, new()
        => Mode == ProxyMode.ChangeTracking ? context.CreateProxy<T>() : new T();

    /// <summary>Changes the database in a context of its own.</summary>
    public async Task Save(Func<AcContext, Task> change)
    {
        await using var context = NewContext();
        await change(context);
        await context.SaveChangesAsync();
    }

    /// <summary>The person as stored, read in a context of its own.</summary>
    public async Task<AcPerson> ReadPerson(int id)
    {
        await using var context = NewContext();
        return await context.People.AsNoTracking().SingleAsync(p => p.Id == id);
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}

/// <summary>The EF model cache is keyed by context type; proxy modes build different models.</summary>
public class ModeModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => (context.GetType(), (context as AcContext)?.Mode, designTime);
}

public static class AcOptions
{
    /// <summary>The usual setup of these tests: ExpressiveSharp resolves instance members.</summary>
    public static void Configure(ComputedOptionsBuilder options)
        => options.AddExpressionResolver(new ExpressiveSharpExpressionResolver());
}
