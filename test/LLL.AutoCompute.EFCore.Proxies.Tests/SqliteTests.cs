using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Proxies.Tests;

/// <summary>A test class with its own in-memory SQLite database, open for the duration of each test.</summary>
public abstract class SqliteTests : IAsyncLifetime
{
    protected SqliteConnection Connection { get; } = new("Data Source=:memory:");

    public virtual async Task InitializeAsync() => await Connection.OpenAsync();

    public virtual async Task DisposeAsync() => await Connection.DisposeAsync();
}

public static class ProxyModeExtensions
{
    /// <summary>Enables the EF Core proxies the mode asks for.</summary>
    public static DbContextOptionsBuilder UseProxies(this DbContextOptionsBuilder builder, ProxyMode mode)
    {
        if (mode is ProxyMode.LazyLoading or ProxyMode.Both)
            builder.UseLazyLoadingProxies();
        if (mode is ProxyMode.ChangeTracking or ProxyMode.Both)
            builder.UseChangeTrackingProxies();
        return builder;
    }

    public static bool TracksChanges(this ProxyMode mode) => mode is ProxyMode.ChangeTracking or ProxyMode.Both;
}
