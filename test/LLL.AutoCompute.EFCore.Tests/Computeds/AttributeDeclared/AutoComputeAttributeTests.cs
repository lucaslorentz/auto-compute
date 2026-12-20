using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests.Computeds.AttributeDeclared;

public class AutoComputeAttributeTests
{
    public static TheoryData<ProxyMode> Modes => new(ProxyMode.None, ProxyMode.LazyLoading, ProxyMode.ChangeTracking);

    private static void Seed(AcContext context, ProxyMode mode)
    {
        AcPerson Person(int id, string name) => mode == ProxyMode.ChangeTracking
            ? Init(context.CreateProxy<AcPerson>(), id, name)
            : Init(new AcPerson(), id, name);
        AcPet Pet(int id, bool cat, AcPerson owner)
        {
            var pet = mode == ProxyMode.ChangeTracking ? context.CreateProxy<AcPet>() : new AcPet();
            pet.Id = id;
            pet.IsCat = cat;
            pet.Owner = owner;
            return pet;
        }
        var alice = Person(1, "Alice");
        var bob = Person(2, "Bob");
        context.AddRange(alice, bob);
        context.AddRange(Pet(1, true, alice), Pet(2, false, alice), Pet(3, true, alice));
    }

    private static AcPerson Init(AcPerson person, int id, string name)
    {
        person.Id = id;
        person.Name = name;
        return person;
    }

    internal static async Task<AcDatabase> CreateDatabase(ProxyMode mode)
        => await AcDatabase.Create(mode, context => Seed(context, mode));

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ComputesOnInitialSaveFromPrivateExpressiveMember(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using var context = database.NewContext();
        var alice = await context.People.SingleAsync(p => p.Id == 1);
        var bob = await context.People.SingleAsync(p => p.Id == 2);

        alice.NumberOfCats.Should().Be(2);
        alice.NameLength.Should().Be(5);
        alice.Description.Should().Be("Alice:3");
        alice.DoubleCats.Should().Be(4);
        bob.NumberOfCats.Should().Be(0);
        bob.Description.Should().Be("Bob:0");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ReadingTheProperty_ReturnsStoredValue_WithoutLoadingDependencies(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using var context = database.NewContext();
        var alice = await context.People.SingleAsync(p => p.Id == 1);

        alice.NumberOfCats.Should().Be(2);
        context.Entry(alice).Collection(p => p.Pets).IsLoaded.Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Queries_UseTheStoredColumn(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using var context = database.NewContext();
        var query = context.People.Where(p => p.NumberOfCats > 0).OrderByDescending(p => p.NumberOfCats).Select(p => p.NumberOfCats);

        var sql = query.ToQueryString();
        sql.Should().Contain("NumberOfCats").And.NotContain("COUNT(").And.NotContain("JOIN");
        (await query.SingleAsync()).Should().Be(2);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ChangingDependencyScalar_UpdatesComputedOnSave(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using (var context = database.NewContext())
        {
            var pet = await context.Pets.SingleAsync(p => p.Id == 2);
            pet.IsCat = true;
            await context.SaveChangesAsync();
        }
        await using (var context = database.NewContext())
        {
            var alice = await context.People.SingleAsync(p => p.Id == 1);
            alice.NumberOfCats.Should().Be(3);
            alice.DoubleCats.Should().Be(6);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AddingAndRemovingChildren_UpdatesComputedOnSave(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using (var context = database.NewContext())
        {
            var bob = await context.People.SingleAsync(p => p.Id == 2);
            var pet = database.New<AcPet>(context);
            pet.IsCat = true;
            bob.Pets.Add(pet);
            await context.SaveChangesAsync();
        }
        await using (var context = database.NewContext())
        {
            (await context.People.SingleAsync(p => p.Id == 2)).NumberOfCats.Should().Be(1);
            var removed = await context.Pets.SingleAsync(p => p.Id == 1);
            context.Pets.Remove(removed);
            await context.SaveChangesAsync();
        }
        await using (var context = database.NewContext())
        {
            (await context.People.SingleAsync(p => p.Id == 1)).NumberOfCats.Should().Be(1);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task MovingChildBetweenParents_UpdatesBoth(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using (var context = database.NewContext())
        {
            var pet = await context.Pets.SingleAsync(p => p.Id == 1);
            pet.OwnerId = 2;
            await context.SaveChangesAsync();
        }
        await using (var context = database.NewContext())
        {
            (await context.People.SingleAsync(p => p.Id == 1)).NumberOfCats.Should().Be(1);
            (await context.People.SingleAsync(p => p.Id == 2)).NumberOfCats.Should().Be(1);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ChangingOwnProperty_UpdatesComputedOnSave(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using (var context = database.NewContext())
        {
            var alice = await context.People.SingleAsync(p => p.Id == 1);
            alice.Name = "Alexandra";
            await context.SaveChangesAsync();
        }
        await using (var context = database.NewContext())
        {
            var alice = await context.People.SingleAsync(p => p.Id == 1);
            alice.NameLength.Should().Be(9);
            alice.Description.Should().Be("Alexandra:3");
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task SaveWithoutRelevantChanges_WritesNothing(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using var context = database.NewContext();
        var alice = await context.People.SingleAsync(p => p.Id == 1);
        _ = alice.NumberOfCats;
        (await context.SaveChangesAsync()).Should().Be(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheModeUnderTestIsActuallyApplied(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using var context = database.NewContext();
        var alice = await context.People.SingleAsync(p => p.Id == 1);
        var isProxy = alice.GetType() != typeof(AcPerson);
        isProxy.Should().Be(mode != ProxyMode.None);
        (alice is System.ComponentModel.INotifyPropertyChanged).Should().Be(mode == ProxyMode.ChangeTracking);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task SyncSaveChanges_UpdatesComputed(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using (var context = database.NewContext())
        {
            var pet = await context.Pets.SingleAsync(p => p.Id == 2);
            pet.IsCat = true;
            context.SaveChanges();
        }
        await using (var context = database.NewContext())
            (await context.People.SingleAsync(p => p.Id == 1)).NumberOfCats.Should().Be(3);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task WorksWithAutoDetectChangesDisabled(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using (var context = database.NewContext())
        {
            context.ChangeTracker.AutoDetectChangesEnabled = false;
            var pet = await context.Pets.SingleAsync(p => p.Id == 2);
            pet.IsCat = true;
            // Snapshot tracking only sees the change on DetectChanges; notification proxies see it right away.
            if (mode != ProxyMode.ChangeTracking)
                context.ChangeTracker.DetectChanges();
            await context.SaveChangesAsync();
        }
        await using (var context = database.NewContext())
            (await context.People.SingleAsync(p => p.Id == 1)).NumberOfCats.Should().Be(3);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ReparentingThroughNavigation_UpdatesBothParents(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using (var context = database.NewContext())
        {
            var alice = await context.People.Include(p => p.Pets).SingleAsync(p => p.Id == 1);
            var bob = await context.People.SingleAsync(p => p.Id == 2);
            var cat = alice.Pets.First(p => p.IsCat);
            alice.Pets.Remove(cat);
            bob.Pets.Add(cat);
            await context.SaveChangesAsync();
        }
        await using (var context = database.NewContext())
        {
            (await context.People.SingleAsync(p => p.Id == 1)).NumberOfCats.Should().Be(1);
            (await context.People.SingleAsync(p => p.Id == 2)).NumberOfCats.Should().Be(1);
            (await context.People.SingleAsync(p => p.Id == 2)).Description.Should().Be("Bob:1");
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task EntityCreatedWithNew_IsHandled_UnlessChangeTrackingProxiesRequireCreateProxy(ProxyMode mode)
    {
        await using var database = await CreateDatabase(mode);
        await using var context = database.NewContext();
        var carol = new AcPerson { Id = 3, Name = "Carol" };
        carol.Pets.Add(new AcPet { Id = 20, IsCat = true });

        if (mode == ProxyMode.ChangeTracking)
        {
            // EF Core itself requires change-tracking proxies to be created by the context (CreateProxy<T>()).
            var add = () => context.Add(carol);
            add.Should().Throw<InvalidOperationException>().WithMessage("*INotifyPropertyChanging*");
            return;
        }

        context.Add(carol);
        await context.SaveChangesAsync();
        carol.NumberOfCats.Should().Be(1);
        (await context.People.Where(p => p.Id == 3).Select(p => p.Description).SingleAsync()).Should().Be("Carol:1");
    }

    [Fact]
    public async Task EntityCreatedWithCreateProxy_IsHandledWithChangeTrackingProxies()
    {
        await using var database = await CreateDatabase(ProxyMode.ChangeTracking);
        await using var context = database.NewContext();
        var carol = context.CreateProxy<AcPerson>();
        carol.Id = 3;
        carol.Name = "Carol";
        var pet = context.CreateProxy<AcPet>();
        pet.Id = 20;
        pet.IsCat = true;
        carol.Pets.Add(pet);
        context.Add(carol);
        await context.SaveChangesAsync();

        carol.NumberOfCats.Should().Be(1);
        (await context.People.Where(p => p.Id == 3).Select(p => p.Description).SingleAsync()).Should().Be("Carol:1");
    }
}
