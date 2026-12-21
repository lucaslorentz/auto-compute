using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests;

/// <summary>In-memory SQLite and context options for the tests that build their own contexts.</summary>
public static class TestDb
{
    public static async Task<SqliteConnection> Open()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>
    /// Options with AutoCompute. The internal service provider is not cached, so each context builds its own model, unless
    /// <paramref name="serviceProviderCaching"/> is on. Without a <paramref name="connection"/> a new one is created and left
    /// closed, which is enough to build a model.
    /// </summary>
    public static DbContextOptions<TContext> Options<TContext>(
        SqliteConnection? connection = null,
        Action<ComputedOptionsBuilder>? autoCompute = null,
        bool serviceProviderCaching = false,
        Action<DbContextOptionsBuilder<TContext>>? configure = null) where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        builder.UseSqlite(connection ?? new SqliteConnection("Data Source=:memory:"));
        configure?.Invoke(builder);
        builder.UseAutoCompute(c => autoCompute?.Invoke(c));
        if (!serviceProviderCaching)
            builder.EnableServiceProviderCaching(false);
        return builder.Options;
    }
}
