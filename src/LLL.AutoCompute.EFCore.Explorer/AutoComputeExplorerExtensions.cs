using System.Reflection;
using LLL.AutoCompute.EFCore.Explorer.Internal;
using LLL.AutoCompute.EFCore.Explorer.Internal.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using LLL.AutoCompute.EFCore.Metadata.Internal;

namespace LLL.AutoCompute.EFCore.Explorer;

public static class AutoComputeExplorerExtensions
{
    public static IServiceCollection AddAutoComputeExplorer(
        this IServiceCollection services,
        Action<AutoComputeExplorerOptions>? configure = null)
    {
        var options = services.AddOptions<AutoComputeExplorerOptions>();
        if (configure != null)
            options.Configure(configure);
        return services;
    }

    private static int ClampPageSize(int? pageSize)
        => Math.Clamp(pageSize ?? 1000, 1, 10_000);

    public static IEndpointConventionBuilder MapAutoComputeExplorer<TDbContext>(
        this IEndpointRouteBuilder endpoints,
        string basePath = "/auto-compute-explorer")
        where TDbContext : DbContext
    {
        basePath = basePath.TrimEnd('/');

        var group = endpoints.MapGroup(basePath);

        var apiGroup = group.MapGroup("/api");

        var options = endpoints.ServiceProvider.GetRequiredService<IOptions<AutoComputeExplorerOptions>>().Value;

        Func<MethodInfo, bool> MethodFilter(DbContext dbContext)
            => options.MethodFilter ?? AutoComputeExplorerHelper.DefaultMethodFilter(dbContext);

        // GET /api/ents
        apiGroup.MapGet("/ents", async (TDbContext dbContext) =>
        {
            var model = dbContext.Model.GetEntityTypes()
                .Where(e => !e.IsOwned())
                .Select(e => new EntModel { Name = e.Name })
                .ToArray();

            return Results.Ok(model);
        });

        // GET /api/ents/{entityName}/schema
        apiGroup.MapGet("/ents/{entityName}", async (string entityName, TDbContext dbContext) =>
        {
            var entityType = dbContext.Model.FindEntityType(entityName);
            if (entityType is null)
                return Results.NotFound();

            var model = await AutoComputeExplorerHelper.MapEntityType(entityType, dbContext, MethodFilter(dbContext));
            return Results.Ok(model);
        });

        // GET /api/ents/{entityName}/items
        apiGroup.MapGet("/ents/{entityName}/items", async (
            string entityName,
            TDbContext dbContext,
            HttpContext httpContext,
            string? include,
            string? inconsistentMember,
            string? pageToken,
            DateTime? since,
            string? search,
            string? sortBy,
            string? parentEntity,
            string? parentId,
            string? navigation,
            CancellationToken cancellationToken,
            bool sortDescending = false,
            int pageSize = 10,
            bool check = false) =>
        {
            var entityType = dbContext.Model.FindEntityType(entityName);
            if (entityType is null)
                return Results.NotFound();

            var filters = httpContext.Request.Query
                .Where(q => q.Key.StartsWith("f_"))
                .ToDictionary(q => q.Key[2..], q => q.Value.ToString());

            IQueryable<object> query;

            // Only the records of one collection of a parent record
            IQueryable<object>? children = null;
            if (parentEntity is not null && parentId is not null && navigation is not null)
            {
                children = await AutoComputeExplorerHelper.Children(dbContext, parentEntity, parentId, navigation, cancellationToken);
                if (children is null)
                    return Results.NotFound();
            }

            if (inconsistentMember is not null)
            {
                var inconsistent = AutoComputeExplorerConsistency.Inconsistent(dbContext, entityType, inconsistentMember,
                    AutoComputeExplorerConsistency.ConsistencySince(entityType, since));
                if (inconsistent is null)
                    return Results.UnprocessableEntity("Computed member not found");

                query = children is null
                    ? inconsistent
                    : AutoComputeExplorerHelper.Within(entityType, inconsistent, children);
            }
            else if (children is not null)
            {
                query = children;
            }
            else
            {
                var setMethod = typeof(DbContext).GetMethod("Set", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance, [typeof(string)])!;
                query = ((IQueryable)setMethod.MakeGenericMethod(entityType.ClrType).Invoke(dbContext, [entityType.Name])!)
                    .OfType<object>();
            }

            var result = await AutoComputeExplorerHelper.GetPaginatedList(
                dbContext,
                entityType,
                query,
                pageToken,
                pageSize,
                include,
                filters,
                search,
                sortBy,
                sortDescending,
                MethodFilter(dbContext),
                check ? (entity, model) => AutoComputeExplorerConsistency.Mark(dbContext, entity, model, cancellationToken) : null);

            return Results.Ok(result);
        });

        // GET /api/ents/{entityName}/items/{id}
        apiGroup.MapGet("/ents/{entityName}/items/{id}", async (
            string entityName,
            string id,
            string? include,
            TDbContext dbContext) =>
        {
            var entityType = dbContext.Model.FindEntityType(entityName);
            if (entityType is null)
                return Results.NotFound();

            var entity = await AutoComputeExplorerHelper.FindAsync(dbContext, entityType, id);
            if (entity is null)
                return Results.NotFound();

            var parsedInclude = include?.Split(",").ToHashSet();
            var model = await AutoComputeExplorerHelper.EntityToModel(dbContext, entity, parsedInclude, MethodFilter(dbContext));
            return Results.Ok(model);
        });

        // POST /api/ents/{entityName}/members/{memberName}/consistency/check-page
        apiGroup.MapPost("/ents/{entityName}/members/{memberName}/consistency/check-page", async (
            string entityName,
            string memberName,
            ConsistencyPageRequest request,
            TDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var computedMember = dbContext.Model.FindEntityType(entityName)?.FindMember(memberName)?.GetComputedMember();
            if (computedMember is null)
                return Results.NotFound();

            var page = await computedMember.CheckPageAsync(
                dbContext, AutoComputeExplorerConsistency.ConsistencySince(computedMember.EntityType, request.Since), request.PageToken, ClampPageSize(request.PageSize), cancellationToken);
            return Results.Ok(page);
        });

        // POST /api/ents/{entityName}/members/{memberName}/consistency/fix-page
        apiGroup.MapPost("/ents/{entityName}/members/{memberName}/consistency/fix-page", async (
            string entityName,
            string memberName,
            ConsistencyPageRequest request,
            TDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var computedMember = dbContext.Model.FindEntityType(entityName)?.FindMember(memberName)?.GetComputedMember();
            if (computedMember is null)
                return Results.NotFound();

            var page = await computedMember.FixPageAsync(
                dbContext, AutoComputeExplorerConsistency.ConsistencySince(computedMember.EntityType, request.Since), request.PageToken, ClampPageSize(request.PageSize), cancellationToken);
            return Results.Ok(page);
        });

        // POST /api/ents/{entityName}/items/{id}/fix
        apiGroup.MapPost("/ents/{entityName}/items/{id}/fix", async (
            string entityName,
            string id,
            FixRequest request,
            TDbContext dbContext) =>
        {
            var entityType = dbContext.Model.FindEntityType(entityName);
            if (entityType is null)
                return Results.NotFound();

            var entity = await AutoComputeExplorerHelper.FindAsync(dbContext, entityType, id);
            if (entity is null)
                return Results.NotFound();

            if (request.MemberName is not null)
            {
                var property = entityType.FindMember(request.MemberName);
                if (property is null)
                    return Results.NotFound();

                var computedMember = property.GetComputedMember();
                if (computedMember is null)
                    return Results.UnprocessableEntity("Member is not computed");

                await computedMember.FixAsync(entity, dbContext);
            }
            else
            {
                foreach (var computedMember in dbContext.Model.GetAllComputedMembers()
                    .Where(c => c.EntityType.IsAssignableFrom(entityType)))
                {
                    await computedMember.FixAsync(entity, dbContext);
                }
            }

            await dbContext.SaveChangesAsync();

            return Results.Ok();
        });

        // GET /api/computeds
        apiGroup.MapGet("/computeds", async (TDbContext dbContext) =>
        {
            var data = new List<EntComputedModel>();

            var sortedComputeds = dbContext.Model.GetAllComputedMembers()
                .OrderBy(c => c.Property.DeclaringType.Name)
                .ThenBy(c => c.Property.Name);

            foreach (var c in sortedComputeds)
                data.Add(await AutoComputeExplorerHelper.MapComputed(c, dbContext));

            return Results.Ok(data.ToArray());
        });

        // GET /api/observers
        apiGroup.MapGet("/observers", async (TDbContext dbContext) =>
        {
            var data = new List<EntObserverModel>();

            foreach (var entityType in dbContext.Model.GetEntityTypes().OrderBy(e => e.Name))
            {
                var observers = entityType.GetComputedObservers();
                if (observers is null) continue;

                foreach (var o in observers)
                    data.Add(await AutoComputeExplorerHelper.MapObserver(o, entityType.Name));
            }

            return Results.Ok(data.ToArray());
        });

        // GET /configuration.json
        group.MapGet("/configuration.json", () => Results.Ok(new { basePath }));

        // Serve embedded static files
        var assembly = typeof(AutoComputeExplorerExtensions).Assembly;
        var fileProvider = new ManifestEmbeddedFileProvider(assembly, "wwwroot");

        group.MapGet("/", (HttpContext context) =>
        {
            if (!context.Request.Path.HasValue || !context.Request.Path.Value.EndsWith("/"))
                return Results.Redirect(context.Request.Path.Value + "/", true);

            var fileInfo = fileProvider.GetFileInfo("index.html");
            return Results.File(fileInfo.CreateReadStream(), "text/html");
        });

        group.MapGet("/{**path}", (string path) =>
        {
            var fileInfo = fileProvider.GetFileInfo(path);
            if (!fileInfo.Exists)
            {
                return Results.File(fileProvider.GetFileInfo("index.html").CreateReadStream(), "text/html");
            }

            var contentType = GetContentType(path);
            return Results.File(fileInfo.CreateReadStream(), contentType);
        });

        return group;
    }

    private static string GetContentType(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".html" => "text/html",
            ".js" => "application/javascript",
            ".css" => "text/css",
            ".json" => "application/json",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".svg" => "image/svg+xml",
            ".ico" => "image/x-icon",
            ".woff" => "font/woff",
            ".woff2" => "font/woff2",
            ".ttf" => "font/ttf",
            ".eot" => "application/vnd.ms-fontobject",
            ".map" => "application/json",
            _ => "application/octet-stream"
        };
    }
}
