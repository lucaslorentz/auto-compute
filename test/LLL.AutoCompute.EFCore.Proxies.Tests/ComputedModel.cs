using System.Collections.ObjectModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LLL.AutoCompute.EFCore.Proxies.Tests;

public class Author
{
    public virtual int Id { get; set; }
    public virtual string Name { get; set; } = "";
    public virtual string Label { get; protected set; } = "";
    public virtual int BookCount { get; protected set; }
    public virtual bool HasBooks { get; protected set; }
    public virtual ICollection<Book> Books { get; set; } = new ObservableCollection<Book>();
}

public class Book
{
    public virtual int Id { get; set; }
    public virtual string Title { get; set; } = "";
    public virtual int AuthorId { get; set; }
    public virtual Author? Author { get; set; }
}

/// <summary>Which of EF Core's proxies are enabled.</summary>
public enum ProxyMode
{
    LazyLoading,
    ChangeTracking,
    Both,
}

/// <summary>
/// EF Core caches the model per context type, so the variant that changes the model (the change tracking strategy)
/// is a type of its own.
/// </summary>
public class ChangeTrackingAuthorContext(DbContextOptions options) : AuthorContext(options, changeTracking: true);

public class AuthorContext(DbContextOptions options, bool changeTracking) : DbContext(options)
{
    public DbSet<Author> Authors => Set<Author>();
    public DbSet<Book> Books => Set<Book>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Change tracking proxies make EF Core read original values, which AutoCompute needs
        if (changeTracking)
            modelBuilder.HasChangeTrackingStrategy(ChangeTrackingStrategy.ChangingAndChangedNotificationsWithOriginalValues);

        // Explicit ids: without this EF Core treats a new entity that has a key set as an existing one
        modelBuilder.Entity<Book>().Property(b => b.Id).ValueGeneratedNever();
        var author = modelBuilder.Entity<Author>();
        author.Property(a => a.Id).ValueGeneratedNever();
        author.HasMany(a => a.Books).WithOne(b => b.Author).HasForeignKey(b => b.AuthorId);
        author.ComputedProperty(a => a.Label, a => a.Name + "!");
        author.ComputedProperty(a => a.BookCount, a => a.Books.Count);
        author.ComputedProperty(a => a.HasBooks, a => a.BookCount > 0);
    }
}

/// <summary>The computed is not virtual, so the proxy could not intercept its read.</summary>
public class NonVirtualAuthor
{
    public virtual int Id { get; set; }
    public virtual ICollection<NonVirtualBook> Books { get; set; } = new ObservableCollection<NonVirtualBook>();
    public int BookCount { get; protected set; }
}

public class NonVirtualBook
{
    public virtual int Id { get; set; }
    public virtual int AuthorId { get; set; }
    public virtual NonVirtualAuthor? Author { get; set; }
}

/// <summary>The collection does not notify, so changing it could not mark the computed stale.</summary>
public class PlainCollectionAuthor
{
    public virtual int Id { get; set; }
    public virtual ICollection<PlainCollectionBook> Books { get; set; } = new List<PlainCollectionBook>();
    public virtual int BookCount { get; protected set; }
}

public class PlainCollectionBook
{
    public virtual int Id { get; set; }
    public virtual int AuthorId { get; set; }
    public virtual PlainCollectionAuthor? Author { get; set; }
}

public class NonVirtualContext(DbContextOptions options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<NonVirtualAuthor>().HasMany(a => a.Books).WithOne(b => b.Author).HasForeignKey(b => b.AuthorId);
        modelBuilder.Entity<NonVirtualAuthor>().ComputedProperty(a => a.BookCount, a => a.Books.Count);
    }
}

public class PlainCollectionContext(DbContextOptions options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PlainCollectionAuthor>().HasMany(a => a.Books).WithOne(b => b.Author).HasForeignKey(b => b.AuthorId);
        modelBuilder.Entity<PlainCollectionAuthor>().ComputedProperty(a => a.BookCount, a => a.Books.Count);
    }
}

/// <summary>Collects what the AutoCompute proxies log.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void Dispose()
    {
    }

    private sealed class Logger(CapturingLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (category.Contains("AutoCompute"))
                provider.Entries.Add((logLevel, formatter(state, exception)));
        }
    }
}
