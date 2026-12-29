using AwesomeAssertions;
using LLL.AutoCompute.EFCore.Metadata.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Data.Sqlite;

namespace LLL.AutoCompute.EFCore.Tests;

public class FixWithoutLazyLoadingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Fix_computes_over_related_records_it_had_to_load(bool loadedBeforehand)
    {
        await using var context = await TestDbContextFactory.Create<PersonDbContext>(
            options => new PersonDbContext(options, new PersonDbContextParams()), useLazyLoadingProxies: false);
        await context.Set<Person>().Where(p => p.Id == PersonDbContext.PersonAId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.NumberOfPets, 9));
        var member = context.Model.FindEntityType(typeof(Person))!.FindProperty(nameof(Person.NumberOfPets))!.GetComputedMember()!;
        context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;

        var wrong = member.QueryInconsistentEntities(context, DateTime.MinValue).OfType<object>().AsTracking().ToArray();
        if (loadedBeforehand)
            await member.LoadDependenciesAsync(context, wrong);
        foreach (var entity in wrong)
            await member.FixAsync(entity, context);
        await context.SaveChangesAsync();

        wrong.Should().ContainSingle();
        (await context.Set<Person>().Where(p => p.Id == PersonDbContext.PersonAId).Select(p => p.NumberOfPets).SingleAsync())
            .Should().Be(1);
    }

    [Theory]
    [InlineData(typeof(PagedOrder), nameof(PagedOrder.Total), QueryTrackingBehavior.TrackAll)]
    [InlineData(typeof(PagedOrder), nameof(PagedOrder.Total), QueryTrackingBehavior.NoTracking)]
    [InlineData(typeof(PagedSource), nameof(PagedSource.Copies), QueryTrackingBehavior.TrackAll)]
    [InlineData(typeof(PagedSource), nameof(PagedSource.Copies), QueryTrackingBehavior.NoTracking)]
    public async Task Fix_queries_nothing_more_once_loaded_for_all_entities(Type type, string name, QueryTrackingBehavior tracking)
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var queries = 0;
        var builder = new DbContextOptionsBuilder<PagingDbContext>();
        builder.UseSqlite(connection).UseAutoCompute()
            .LogTo(_ => queries++, [RelationalEventId.CommandExecuted]);
        using var context = new PagingDbContext(builder.Options);
        context.Database.EnsureCreated();
        for (var i = 1; i <= 3; i++)
        {
            context.Add(new PagedOrder { Items = { new PagedOrderItem { Price = i } } });
            context.Add(new PagedSource { Values = { new PagedSourceValue { Value = i } } });
        }
        await context.SaveChangesAsync();
        await context.Database.ExecuteSqlRawAsync("UPDATE PagedOrder SET Total = 0; UPDATE PagedCopy SET Value = 0;");
        context.ChangeTracker.Clear();
        context.ChangeTracker.QueryTrackingBehavior = tracking;

        var entityType = context.Model.FindEntityType(type)!;
        var member = (entityType.FindProperty(name)?.GetComputedMember() ?? entityType.FindNavigation(name)!.GetComputedMember())!;
        var wrong = member.QueryInconsistentEntities(context, DateTime.MinValue).OfType<object>().AsTracking().ToArray();
        await member.LoadDependenciesAsync(context, wrong);

        queries = 0;
        foreach (var entity in wrong)
            await member.FixAsync(entity, context);
        queries.Should().Be(0);

        await context.SaveChangesAsync();
        wrong.Should().HaveCount(3);
        (await member.CheckConsistencyAsync(context, DateTime.MinValue)).InconsistentCount.Should().Be(0);
    }

    [Fact]
    public async Task Fix_queries_nothing_more_for_navigations_inside_the_computed_items()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var queries = 0;
        var builder = new DbContextOptionsBuilder<AlbumContext>();
        builder.UseSqlite(connection).UseAutoCompute()
            .LogTo(_ => queries++, [RelationalEventId.CommandExecuted]);
        using var context = new AlbumContext(builder.Options);
        context.Database.EnsureCreated();
        for (var i = 1; i <= 3; i++)
            context.Add(new Album { Tracks = { new Track { Number = 1, Notes = { new TrackNote { Text = "a" } } }, new Track { Number = 2, Notes = { new TrackNote { Text = "b" } } } } });
        await context.SaveChangesAsync();
        await context.Database.ExecuteSqlRawAsync("UPDATE CopyNote SET Text = 'wrong'");
        context.ChangeTracker.Clear();

        var member = context.Model.FindEntityType(typeof(Album))!.FindNavigation(nameof(Album.Copies))!.GetComputedMember()!;
        var albums = await context.Set<Album>().ToArrayAsync();
        await member.LoadDependenciesAsync(context, albums);

        queries = 0;
        foreach (var album in albums)
            await member.FixAsync(album, context);
        queries.Should().Be(0);

        await context.SaveChangesAsync();
        (await context.Set<CopyNote>().Select(n => n.Text).ToListAsync())
            .Should().BeEquivalentTo(["a", "a", "a", "b", "b", "b"]);
    }

    [Theory]
    [InlineData("fix")]
    [InlineData("page")]
    [InlineData("save")]
    public async Task Related_records_are_loaded_for_composite_keys(string path)
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var builder = new DbContextOptionsBuilder<InvoiceContext>();
        builder.UseSqlite(connection).UseAutoCompute();
        using var context = new InvoiceContext(builder.Options);
        context.Database.EnsureCreated();
        context.Add(new Invoice { Year = 2026, Number = 1, Lines = { new InvoiceLine { Value = 5 } } });
        await context.SaveChangesAsync();
        if (path != "save")
            await context.Database.ExecuteSqlRawAsync("UPDATE Invoice SET Total = 0; UPDATE InvoiceCopy SET Value = 0;");
        context.ChangeTracker.Clear();

        var entityType = context.Model.FindEntityType(typeof(Invoice))!;
        var total = entityType.FindProperty(nameof(Invoice.Total))!.GetComputedMember()!;
        var copies = entityType.FindNavigation(nameof(Invoice.Copies))!.GetComputedMember()!;

        if (path == "page")
        {
            await total.FixPageAsync(context, DateTime.MinValue, null, 10);
            await copies.FixPageAsync(context, DateTime.MinValue, null, 10);
        }
        else
        {
            var invoice = await context.Set<Invoice>().SingleAsync();
            if (path == "fix")
            {
                await total.FixAsync(invoice, context);
                await copies.FixAsync(invoice, context);
            }
            else
            {
                context.Add(new InvoiceLine { Value = 2, Invoice = invoice });
            }
            await context.SaveChangesAsync();
        }

        context.ChangeTracker.Clear();
        int[] expected = path == "save" ? [5, 2] : [5];
        (await context.Set<Invoice>().Select(i => i.Total).SingleAsync()).Should().Be(expected.Sum());
        (await context.Set<InvoiceCopy>().Select(c => c.Value).ToListAsync()).Should().BeEquivalentTo(expected);
    }

    private class Invoice
    {
        public int Year { get; set; }
        public int Number { get; set; }
        public int Total { get; private set; }
        public List<InvoiceLine> Lines { get; set; } = [];
        public List<InvoiceCopy> Copies { get; private set; } = [];
    }

    private class InvoiceLine
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public Invoice Invoice { get; set; } = null!;
    }

    private class InvoiceCopy
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public Invoice Invoice { get; set; } = null!;
    }

    private class InvoiceContext(DbContextOptions<InvoiceContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var invoice = modelBuilder.Entity<Invoice>().ToTable("Invoice");
            invoice.HasKey(i => new { i.Year, i.Number });
            invoice.Property(i => i.Number).ValueGeneratedNever();
            invoice.HasMany(i => i.Lines).WithOne(l => l.Invoice);
            invoice.HasMany(i => i.Copies).WithOne(c => c.Invoice);
            modelBuilder.Entity<InvoiceCopy>().ToTable("InvoiceCopy");
            invoice.ComputedProperty(i => i.Total, i => i.Lines.Sum(l => l.Value));
            invoice.ComputedNavigation(
                i => i.Copies,
                i => i.Lines.Select(l => new InvoiceCopy { Value = l.Value }).ToList(),
                configure: c => c.ReuseItemsByKey(x => new { x.Value }));
        }
    }

    private class Album
    {
        public int Id { get; set; }
        public List<Track> Tracks { get; set; } = [];
        public List<TrackCopy> Copies { get; private set; } = [];
    }

    private class Track
    {
        public int Id { get; set; }
        public int Number { get; set; }
        public Album Album { get; set; } = null!;
        public List<TrackNote> Notes { get; set; } = [];
    }

    private class TrackNote
    {
        public int Id { get; set; }
        public string Text { get; set; } = "";
        public Track Track { get; set; } = null!;
    }

    private class TrackCopy
    {
        public int Id { get; set; }
        public int Number { get; set; }
        public Album Album { get; set; } = null!;
        public List<CopyNote> Notes { get; set; } = [];
    }

    private class CopyNote
    {
        public int Id { get; set; }
        public string Text { get; set; } = "";
        public TrackCopy Copy { get; set; } = null!;
    }

    private class AlbumContext(DbContextOptions<AlbumContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Album>().HasMany(a => a.Tracks).WithOne(t => t.Album);
            modelBuilder.Entity<Album>().HasMany(a => a.Copies).WithOne(c => c.Album);
            modelBuilder.Entity<Track>().HasMany(t => t.Notes).WithOne(n => n.Track);
            modelBuilder.Entity<TrackCopy>().ToTable("TrackCopy").HasMany(c => c.Notes).WithOne(n => n.Copy);
            modelBuilder.Entity<CopyNote>().ToTable("CopyNote");
            modelBuilder.Entity<Album>().ComputedNavigation(
                a => a.Copies,
                a => a.Tracks.Select(t => new TrackCopy
                {
                    Number = t.Number,
                    Notes = t.Notes.Select(n => new CopyNote { Text = n.Text }).ToList()
                }).ToList(),
                configure: c => c.ReuseItemsByKey(x => new { x.Number }));
        }
    }
}
