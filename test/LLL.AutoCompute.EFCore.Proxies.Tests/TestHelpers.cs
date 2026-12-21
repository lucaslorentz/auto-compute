using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit.Sdk;

namespace LLL.AutoCompute.EFCore.Proxies.Tests;

public static class Sqlite
{
    /// <summary>A new in-memory database, which lives while the connection is open.</summary>
    public static SqliteConnection Open()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        return connection;
    }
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

/// <summary>Runs a theory once for each <see cref="ProxyMode"/>.</summary>
public sealed class AllProxyModesAttribute : DataAttribute
{
    public override IEnumerable<object[]> GetData(MethodInfo testMethod)
        => Enum.GetValues<ProxyMode>().Select(mode => new object[] { mode });
}
