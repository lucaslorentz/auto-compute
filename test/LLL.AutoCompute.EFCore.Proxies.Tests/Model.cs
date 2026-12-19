using System.ComponentModel;
using Castle.DynamicProxy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Proxies.Tests;

public class Blog
{
    public virtual int Id { get; set; }
    public virtual string Name { get; set; } = "";
    public virtual ICollection<Post> Posts { get; set; } = new System.Collections.ObjectModel.ObservableCollection<Post>();
}

public class Post
{
    public virtual int Id { get; set; }
    public virtual string Title { get; set; } = "";
    public virtual int BlogId { get; set; }
    public virtual Blog? Blog { get; set; }
}

public record Tag
{
    public virtual int Id { get; set; }
    public virtual string Label { get; set; } = "";
}

public class BlogContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<Blog> Blogs => Set<Blog>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<Tag> Tags => Set<Tag>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Post>().HasOne(p => p.Blog).WithMany(b => b.Posts).HasForeignKey(p => p.BlogId);
}

/// <summary>Where the test interceptors write what they saw. Flows with the test, so tests do not see each other.</summary>
public static class Log
{
    private static readonly AsyncLocal<List<string>?> Current = new();

    public static List<string> Start() => Current.Value = [];

    public static void Add(string entry) => Current.Value?.Add(entry);
}

/// <summary>Logs around every call, and what the navigation looked like when the call reached it.</summary>
public class FirstInterceptor(DbContext context, IEntityType entityType) : RecordingInterceptor("A", context, entityType);

public class SecondInterceptor(DbContext context, IEntityType entityType) : RecordingInterceptor("B", context, entityType);

public abstract class RecordingInterceptor(string name, DbContext context, IEntityType entityType) : IInterceptor
{
    public DbContext Context { get; } = context;
    public IEntityType EntityType { get; } = entityType;

    public virtual void Intercept(IInvocation invocation)
    {
        Log.Add($"{name}:{invocation.Method.Name}>");
        invocation.Proceed();
        Log.Add($"{name}:{invocation.Method.Name}<");
    }
}

/// <summary>Records, when a call to Posts reaches it, whether the collection had already been loaded.</summary>
public class LoadedProbeInterceptor(DbContext context, IEntityType entityType) : IInterceptor
{
    public void Intercept(IInvocation invocation)
    {
        if (invocation.Method.Name == "get_Posts")
            Log.Add($"probe:loaded={context.Entry(invocation.Proxy).Collection("Posts").IsLoaded}");

        invocation.Proceed();
    }
}

/// <summary>Only an entity type in the constructor, as the Carbono interceptor that loads a navigation before setting it.</summary>
public class EntityTypeOnlyInterceptor(IEntityType entityType) : IInterceptor
{
    public void Intercept(IInvocation invocation)
    {
        Log.Add($"entityTypeOnly:{entityType.ClrType.Name}:{invocation.Method.Name}");
        invocation.Proceed();
    }
}

/// <summary>No usable constructor.</summary>
public class WrongConstructorInterceptor(string notSupported) : IInterceptor
{
    public string NotSupported { get; } = notSupported;

    public void Intercept(IInvocation invocation) => invocation.Proceed();
}
