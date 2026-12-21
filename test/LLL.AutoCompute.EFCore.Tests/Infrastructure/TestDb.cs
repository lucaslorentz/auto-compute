using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Tests;

/// <summary>A context whose model is given by the test.</summary>
public class ModelDbContext(DbContextOptions options, Action<ModelBuilder> configureModel) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => configureModel(modelBuilder);
}

/// <summary>In-memory SQLite and context options for the tests that build their own models.</summary>
public static class TestDb
{
    /// <summary>
    /// Options with AutoCompute. The internal service provider is not cached, so each context builds its own model, unless
    /// <paramref name="serviceProviderCaching"/> is on. Without a <paramref name="connection"/>, each context has its own database.
    /// </summary>
    public static DbContextOptions<TContext> Options<TContext>(
        SqliteConnection? connection = null,
        Action<ComputedOptionsBuilder>? autoCompute = null,
        bool serviceProviderCaching = false) where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        builder.UseSqlite(connection ?? new SqliteConnection("Data Source=:memory:"));
        builder.UseAutoCompute(c => autoCompute?.Invoke(c));
        builder.EnableServiceProviderCaching(serviceProviderCaching);
        return builder.Options;
    }

    public static async Task<SqliteConnection> Open()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>A context with this model over its own database, already created. The database lives as long as the context.</summary>
    public static async Task<ModelDbContext> CreateContext(
        Action<ModelBuilder> configureModel,
        Action<ComputedOptionsBuilder>? autoCompute = null)
    {
        var context = new ModelDbContext(Options<ModelDbContext>(autoCompute: autoCompute), configureModel);
        await context.Database.OpenConnectionAsync();
        await context.Database.EnsureCreatedAsync();
        return context;
    }

    public static IModel BuildModel(
        Action<ModelBuilder> configureModel,
        Action<ComputedOptionsBuilder>? autoCompute = null,
        bool serviceProviderCaching = false)
    {
        using var context = new ModelDbContext(
            Options<ModelDbContext>(autoCompute: autoCompute, serviceProviderCaching: serviceProviderCaching), configureModel);
        return context.Model;
    }

    /// <summary>The exception thrown when building a model that AutoCompute must reject.</summary>
    public static Exception GetModelError(
        Action<ModelBuilder> configureModel,
        Action<ComputedOptionsBuilder>? autoCompute = null,
        bool serviceProviderCaching = false)
        => Assert.ThrowsAny<Exception>(() => BuildModel(configureModel, autoCompute, serviceProviderCaching));
}
