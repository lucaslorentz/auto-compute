using AwesomeAssertions;
using LLL.AutoCompute.EFCore.Metadata.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace LLL.AutoCompute.EFCore.Tests.Computeds;

public class PagedConsistencyTests
{
    private static readonly DateTime All = PagingDbContext.Start;

    private static Task<PagingDbContext> CreateContext()
        => TestDbContextFactory.Create(options => new PagingDbContext(options));

    private static ComputedMember Member<T>(DbContext context, string name)
        => context.Model.FindEntityType(typeof(T))!.FindProperty(name)!.GetComputedMember()!;

    // Corrupts the stored value of every 7th item (ids 7, 14, ...) behind the library's back
    private static async Task<int> CorruptItems(DbContext context)
    {
        await context.Database.ExecuteSqlRawAsync("UPDATE PagedItem SET Label = 'bad' WHERE Id % 7 = 0");
        return PagingDbContext.ItemCount / 7;
    }

    private static async Task<(int Checked, int Inconsistent, int Pages)> CheckAll(
        ComputedMember member, DbContext context, DateTime since, int pageSize)
    {
        string? pageToken = null;
        int total = 0, bad = 0, pages = 0;
        do
        {
            var page = await member.CheckPageAsync(context, since, pageToken, pageSize);
            total += page.CheckedCount;
            bad += page.InconsistentCount;
            pages++;
            pageToken = page.NextPageToken;
        } while (pageToken is not null);
        return (total, bad, pages);
    }

    [Fact]
    public async Task CheckPages_MatchFullCheck()
    {
        using var context = await CreateContext();
        var expected = await CorruptItems(context);
        var member = Member<PagedItem>(context, nameof(PagedItem.Label));

        var full = await member.CheckConsistencyAsync(context, PagingDbContext.Start);
        var (total, bad, pages) = await CheckAll(member, context, All, 100);

        full.InconsistentCount.Should().Be(expected);
        total.Should().Be(PagingDbContext.ItemCount).And.Be(full.TotalCount);
        bad.Should().Be(expected);
        pages.Should().Be(3);
    }

    [Fact]
    public async Task CheckPages_ExactMultipleOfPageSize_Terminates()
    {
        using var context = await CreateContext();
        var member = Member<PagedItem>(context, nameof(PagedItem.Label));

        // 250 rows / 125 = exactly 2 full pages, the token of the 2nd leads to an empty 3rd
        var (total, _, pages) = await CheckAll(member, context, All, 125);

        total.Should().Be(250);
        pages.Should().BeLessThanOrEqualTo(3);
    }

    [Fact]
    public async Task CheckPages_CompositeKey()
    {
        using var context = await CreateContext();
        await context.Database.ExecuteSqlRawAsync("UPDATE PagedLine SET Total = 0 WHERE Qty % 10 = 0");
        var member = Member<PagedLine>(context, nameof(PagedLine.Total));

        var (total, bad, pages) = await CheckAll(member, context, All, 25);

        total.Should().Be(120);
        bad.Should().Be(12); // 4 per order x 3 orders
        pages.Should().BeGreaterThan(1);
    }

    [Fact]
    public async Task CheckPages_Since_LimitsScope()
    {
        using var context = await CreateContext();
        var member = Member<PagedItem>(context, nameof(PagedItem.Label));

        var since = PagingDbContext.Start.AddDays(201);
        var (total, _, _) = await CheckAll(member, context, since, 20);

        total.Should().Be(50);
    }

    [Fact]
    public async Task FixPages_PageByPage_FixesEverything()
    {
        using var context = await CreateContext();
        var expected = await CorruptItems(context);
        var member = Member<PagedItem>(context, nameof(PagedItem.Label));

        string? pageToken = null;
        int fixedCount = 0, pages = 0;
        do
        {
            var page = await member.FixPageAsync(context, All, pageToken, 10);
            fixedCount += page.FixedCount;
            pages++;
            pageToken = page.NextPageToken;
        } while (pageToken is not null);

        fixedCount.Should().Be(expected);
        pages.Should().BeGreaterThan(1);
        (await member.CheckConsistencyAsync(context, PagingDbContext.Start)).InconsistentCount.Should().Be(0);
    }

    [Fact]
    public async Task FixPages_Saves_WhereQueriesDoNotTrack()
    {
        using var context = await CreateContext();
        await CorruptItems(context);
        context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        var member = Member<PagedItem>(context, nameof(PagedItem.Label));

        await member.FixPageAsync(context, All, null, 1000);

        (await member.CheckConsistencyAsync(context, PagingDbContext.Start)).InconsistentCount.Should().Be(0);
    }

    [Fact]
    public async Task FixPages_CompositeKey()
    {
        using var context = await CreateContext();
        await context.Database.ExecuteSqlRawAsync("UPDATE PagedLine SET Total = 0 WHERE Qty % 10 = 0");
        var member = Member<PagedLine>(context, nameof(PagedLine.Total));

        string? pageToken = null;
        int fixedCount = 0;
        do
        {
            var page = await member.FixPageAsync(context, All, pageToken, 5);
            fixedCount += page.FixedCount;
            pageToken = page.NextPageToken;
        } while (pageToken is not null);

        fixedCount.Should().Be(12);
        (await member.CheckConsistencyAsync(context, PagingDbContext.Start)).InconsistentCount.Should().Be(0);
    }

    [Fact]
    public async Task FixPages_LoadWhatTheExpressionReads()
    {
        using var context = await CreateContext();
        await context.Database.ExecuteSqlRawAsync("UPDATE PagedOrder SET Total = 999");
        context.ChangeTracker.Clear();
        context.ChangeTracker.LazyLoadingEnabled = false;
        var member = Member<PagedOrder>(context, nameof(PagedOrder.Total));

        var page = await member.FixPageAsync(context, All, null, 100);

        page.FixedCount.Should().Be(5);
        var totals = await context.Set<PagedOrder>().AsNoTracking().OrderBy(o => o.Id).Select(o => o.Total).ToListAsync();
        totals.Should().Equal(11, 12, 13, 14, 15);
    }

    [Theory]
    [InlineData(typeof(PagedShadowKey))]
    [InlineData(typeof(PagedEnumKey))]
    [InlineData(typeof(PagedStrongKey))]
    public async Task CheckAndFixPages_UnusualKeys(Type type)
    {
        using var context = await CreateContext();
        await context.Database.ExecuteSqlRawAsync($"UPDATE {type.Name} SET Total = 999 WHERE Qty IN (2, 4)");
        context.ChangeTracker.Clear();
        var member = context.Model.FindEntityType(type)!.FindProperty("Total")!.GetComputedMember()!;

        var (total, bad, _) = await CheckAll(member, context, All, 2);
        total.Should().Be(5);
        bad.Should().Be(2);

        string? pageToken = null;
        var fixedCount = 0;
        do
        {
            var page = await member.FixPageAsync(context, All, pageToken, 1);
            fixedCount += page.FixedCount;
            pageToken = page.NextPageToken;
        } while (pageToken is not null);

        fixedCount.Should().Be(2);
        (await CheckAll(member, context, All, 100)).Inconsistent.Should().Be(0);
    }

    [Fact]
    public async Task CheckPages_Advance_WhenQueriesDoNotTrack()
    {
        using var context = await CreateContext();
        context.ChangeTracker.Clear();
        context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        var member = Member<PagedShadowKey>(context, nameof(PagedShadowKey.Total));

        string? pageToken = null;
        var total = 0;
        for (var page = 0; page < 10 && (page == 0 || pageToken is not null); page++)
        {
            var result = await member.CheckPageAsync(context, All, pageToken, 2);
            total += result.CheckedCount;
            pageToken = result.NextPageToken;
        }

        pageToken.Should().BeNull();
        total.Should().Be(5);
    }

    // Rows deleted between two reads of a page would move its end past rows nobody checked
    [Fact]
    public async Task CheckPage_ReadsThePageOnce()
    {
        var commands = new List<string>();
        var options = new DbContextOptionsBuilder<PagingDbContext>()
            .UseSqlite(await TestDb.Open())
            .UseAutoCompute()
            .LogTo(commands.Add, [RelationalEventId.CommandExecuted])
            .Options;
        using var context = new PagingDbContext(options);
        await context.Database.EnsureCreatedAsync();
        context.SeedData();
        await context.SaveChangesAsync();
        commands.Clear();

        await Member<PagedItem>(context, nameof(PagedItem.Label)).CheckPageAsync(context, All, null, 100);

        commands.Should().ContainSingle();
    }

    [Fact]
    public async Task Pages_NeedAtLeastOneRecord()
    {
        using var context = await CreateContext();
        var member = Member<PagedItem>(context, nameof(PagedItem.Label));

        await member.Invoking(m => m.CheckPageAsync(context, All, null, 0)).Should().ThrowAsync<ArgumentOutOfRangeException>();
        await member.Invoking(m => m.FixPageAsync(context, All, null, 0)).Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task CheckPages_ComputedNavigation()
    {
        using var context = await CreateContext();
        await context.Database.ExecuteSqlRawAsync("UPDATE PagedCopy SET Value = 99 WHERE Value IN (2, 4)");
        context.ChangeTracker.Clear();
        var member = context.Model.FindEntityType(typeof(PagedSource))!.FindNavigation(nameof(PagedSource.Copies))!.GetComputedMember()!;

        var (total, bad, _) = await CheckAll(member, context, All, 2);

        total.Should().Be(5);
        bad.Should().Be(2);
    }
}
