using AwesomeAssertions;
using LLL.AutoCompute.EFCore.Metadata.Internal;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Tests.Computeds.AttributeDeclared;

[Collection("AutoComputed design time")]
public class AutoComputeAttributeModelTests
{
    private static DbContextOptions Options<TContext>(SqliteConnection? connection = null) where TContext : DbContext
        => new DbContextOptionsBuilder<TContext>()
            .UseSqlite(connection ?? new SqliteConnection("Data Source=:memory:"))
            .UseAutoCompute(AcOptions.Configure)
            .EnableServiceProviderCaching(false)
            .Options;

    private static DbContextOptions ProxyOptions<TContext>() where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        builder.UseSqlite(new SqliteConnection("Data Source=:memory:")).UseChangeTrackingProxies().UseAutoCompute(AcOptions.Configure)
            .EnableServiceProviderCaching(false);
        return builder.Options;
    }

    private static IModel BuildModel<TEntity>() where TEntity : class
    {
        using var context = new AcSingleEntityContext<TEntity>(Options<AcSingleEntityContext<TEntity>>());
        return context.Model;
    }

    [Fact]
    public async Task FluentApiTakesPrecedenceAndIgnoreIsRespected()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new AcOverrideContext(Options<AcOverrideContext>(connection));
        await context.Database.EnsureCreatedAsync();
        var person = new AcPerson { Id = 1, Name = "Alice" };
        context.Add(person);
        await context.SaveChangesAsync();

        context.Entry(person).Property(p => p.NumberOfCats).CurrentValue.Should().Be(105);
        context.Model.FindEntityType(typeof(AcPerson))!.FindProperty(nameof(AcPerson.Description)).Should().BeNull();
    }

    [Fact]
    public async Task NotMappedIsRespected()
    {
        using var context = new AcSingleEntityContext<AcNotMapped>(Options<AcSingleEntityContext<AcNotMapped>>());
        context.Model.FindEntityType(typeof(AcNotMapped))!.FindProperty(nameof(AcNotMapped.Length)).Should().BeNull();
        await Task.CompletedTask;
    }

    [Fact]
    public async Task InheritedPropertyIsRegisteredOnce_AndAppliesToDerivedTypes()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new AcInheritanceContext(Options<AcInheritanceContext>(connection));
        await context.Database.EnsureCreatedAsync();
        context.Add(new AcDerived { Value = 3 });
        context.Add(new AcBase { Value = 4 });
        await context.SaveChangesAsync();

        (await context.Set<AcDerived>().Select(e => e.Doubled).SingleAsync()).Should().Be(6);
        (await context.Set<AcBase>().OrderBy(e => e.Value).Select(e => e.Doubled).ToArrayAsync()).Should().Equal(6, 8);
        context.Model.GetAllComputedMembers().Should().HaveCount(1);
    }

    [Fact]
    public async Task VirtualComputation_DispatchesToTheOverrideOfTheRuntimeType()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using (var context = new AcShapeContext(Options<AcShapeContext>(connection)))
        {
            await context.Database.EnsureCreatedAsync();
            context.AddRange(new AcShape { Id = 1 }, new AcSquare { Id = 2, W = 4 }, new AcRound { Id = 3, R = 2 });
            await context.SaveChangesAsync();
        }
        await using (var context = new AcShapeContext(Options<AcShapeContext>(connection)))
        {
            (await context.Set<AcShape>().OrderBy(s => s.Id).Select(s => s.AreaValue).ToArrayAsync())
                .Should().Equal(6, 16, 12);

            // Dependencies that exist only on a subclass are tracked too.
            (await context.Set<AcSquare>().SingleAsync()).W = 5;
            (await context.Set<AcRound>().SingleAsync()).R = 3;
            (await context.Set<AcShape>().SingleAsync(s => s.Id == 1)).H = 10;
            await context.SaveChangesAsync();
        }
        await using (var context = new AcShapeContext(Options<AcShapeContext>(connection)))
            (await context.Set<AcShape>().OrderBy(s => s.Id).Select(s => s.AreaValue).ToArrayAsync())
                .Should().Equal(20, 25, 27);
    }

    [Fact]
    public async Task OverloadedName_UsesTheParameterlessOverload()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new AcSingleEntityContext<AcOverloaded>(Options<AcSingleEntityContext<AcOverloaded>>(connection));
        await context.Database.EnsureCreatedAsync();
        var entity = new AcOverloaded { Id = 1, Source = 21 };
        context.Add(entity);
        await context.SaveChangesAsync();

        entity.Value.Should().Be(42);
        entity.Source = 5;
        await context.SaveChangesAsync();
        entity.Value.Should().Be(10);
    }

    [Fact]
    public void WrongReturnType_ThrowsClearError()
        => ((Action)(() => BuildModel<AcWrongReturnType>())).Should().Throw<Exception>()
            .Which.ToString().Should().Contain("returns Int64 but the property is Int32");

    [Fact]
    public void MemberWithParameters_ThrowsClearError()
        => ((Action)(() => BuildModel<AcHasParameters>())).Should().Throw<Exception>()
            .Which.ToString().Should().Contain("has no parameterless overload");

    [Fact]
    public void PropertyWithoutSetter_ThrowsClearError()
        => ((Action)(() => BuildModel<AcNoSetter>())).Should().Throw<Exception>();

    [Fact]
    public void SelfReferencingComputed_IsRejected()
        => ((Action)(() => BuildModel<AcCyclic>())).Should().Throw<Exception>()
            .Which.ToString().Should().Contain("computed expression");

    [Fact]
    public async Task ConsistencyCheckDetectsCorruptStorageAndFixRepairsIt()
    {
        await using var database = await AcDatabase.Create(ProxyMode.None, c =>
        {
            var alice = new AcPerson { Id = 1, Name = "Alice" };
            c.Add(alice);
            c.AddRange(new AcPet { Id = 1, IsCat = true, Owner = alice }, new AcPet { Id = 2, IsCat = true, Owner = alice });
        });
        await using var context = database.NewContext();
        await context.People.Where(p => p.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(p => p.NumberOfCats, 9));
        var member = context.Model.FindEntityType(typeof(AcPerson))!.FindProperty(nameof(AcPerson.NumberOfCats))!.GetComputedMember()!;

        (await member.QueryInconsistentEntities(context, DateTime.MinValue).Cast<AcPerson>().SingleAsync()).Id.Should().Be(1);
        var person = await context.People.Include(p => p.Pets).SingleAsync(p => p.Id == 1);
        await member.FixAsync(person, context);
        await context.SaveChangesAsync();
        (await member.QueryInconsistentEntities(context, DateTime.MinValue).Cast<AcPerson>().CountAsync()).Should().Be(0);
        (await context.People.Where(p => p.Id == 1).Select(p => p.NumberOfCats).SingleAsync()).Should().Be(2);
    }

    [Fact]
    public async Task DesignTimeModelHasTheColumn_AndMigrationBackfillGetsAHash()
    {
        var optionsBuilder = new DbContextOptionsBuilder<AcContext>().UseSqlite("Data Source=:memory:")
            .EnableServiceProviderCaching(false);
        optionsBuilder.UseAutoCompute(c => c.AddExpressionResolver(new LLL.AutoCompute.ExpressiveSharp.ExpressiveSharpExpressionResolver()).EnableBackfillInMigrations());
        using var context = new AcContext(optionsBuilder.Options, ProxyMode.None);
        var previous = EF.IsDesignTime;
        try
        {
            EF.IsDesignTime = true;
            var model = context.GetService<IDesignTimeModel>().Model;
            var property = model.FindEntityType(typeof(AcPerson))!.FindProperty(nameof(AcPerson.NumberOfCats))!;
            property[AutoComputeAnnotationNames.Hash].Should().BeOfType<string>().Which.Should().HaveLength(64);
            property.GetAnnotations().Should().NotContain(a => a.Name.StartsWith(AutoComputeAnnotationNames.TempPrefix));
            model.GetRelationalModel().Tables.Single(t => t.Name == "People").Columns
                .Should().Contain(c => c.Name == nameof(AcPerson.NumberOfCats));
        }
        finally
        {
            EF.IsDesignTime = previous;
            Metadata.Internal.DesignTimeComputedStore.Factories = null;
        }
        await Task.CompletedTask;
    }

    // Change-tracking proxies only accept the two "Changing and Changed" strategies; of those, only
    // the WithOriginalValues one keeps what computeds need.
}

[CollectionDefinition("AutoComputed design time", DisableParallelization = true)]
public class AutoComputedDesignTimeCollection;
