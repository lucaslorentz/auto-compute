using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Proxies;
using Microsoft.Extensions.Logging;

namespace LLL.AutoCompute.EFCore.Proxies.Tests;

public class AutoComputeProxiesTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly CapturingLoggerProvider _logs = new();

    public async Task InitializeAsync() => await _connection.OpenAsync();

    public async Task DisposeAsync() => await _connection.DisposeAsync();

    private AuthorContext CreateContext(ProxyMode mode, bool autoComputeProxies = true)
    {
        var builder = new DbContextOptionsBuilder()
            .UseSqlite(_connection)
            .UseLoggerFactory(LoggerFactory.Create(b => b.SetMinimumLevel(LogLevel.Debug).AddProvider(_logs)))
            .UseAutoCompute();

        if (mode is ProxyMode.LazyLoading or ProxyMode.Both)
            builder.UseLazyLoadingProxies();
        if (mode is ProxyMode.ChangeTracking or ProxyMode.Both)
            builder.UseChangeTrackingProxies();
        if (autoComputeProxies)
            builder.UseAutoComputeProxies();

        return mode is ProxyMode.ChangeTracking or ProxyMode.Both
            ? new ChangeTrackingAuthorContext(builder.Options)
            : new AuthorContext(builder.Options, changeTracking: false);
    }

    /// <summary>An author with two books, saved, so the stored computeds are 2 / true / "name!".</summary>
    private async Task<AuthorContext> CreateContextWithAuthor(ProxyMode mode, bool autoComputeProxies = true)
    {
        await using (var seed = CreateContext(mode, autoComputeProxies))
        {
            await seed.Database.EnsureCreatedAsync();
            var author = seed.CreateProxy<Author>(a => { a.Id = 1; a.Name = "name"; });
            author.Books.Add(seed.CreateProxy<Book>(b => { b.Id = 1; b.Title = "first"; }));
            author.Books.Add(seed.CreateProxy<Book>(b => { b.Id = 2; b.Title = "second"; }));
            seed.Add(author);
            await seed.SaveChangesAsync();
        }

        _logs.Entries.Clear();
        return CreateContext(mode, autoComputeProxies);
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task StoredValuesAreThereBeforeAnythingChanges(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode);

        var author = context.Authors.Single();

        author.Label.Should().Be("name!");
        author.BookCount.Should().Be(2);
        author.HasBooks.Should().BeTrue();
        _logs.Entries.Should().NotContain(e => e.Message.Contains("Updating value before reading"));
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task AddingToACollection_RecomputesOnRead_BeforeSaving(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode);
        var author = context.Authors.Include(a => a.Books).Single();
        _ = author.Books.Count; // watching the collection starts when it is read

        author.Books.Add(context.CreateProxy<Book>(b => { b.Id = 3; b.Title = "third"; }));

        author.BookCount.Should().Be(3);
        author.HasBooks.Should().BeTrue();
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.Both)]
    public async Task ALazyLoadedCollection_IsWatchedToo(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode);
        var author = context.Authors.Single();

        author.Books.Add(context.CreateProxy<Book>(b => { b.Id = 3; b.Title = "third"; })); // loads the collection first

        author.BookCount.Should().Be(3);
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task WithoutTheProxy_TheStoredValueIsReturnedUntilSaving(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode, autoComputeProxies: false);
        var author = context.Authors.Include(a => a.Books).Single();
        _ = author.Books.Count;

        author.Books.Add(context.CreateProxy<Book>(b => { b.Id = 3; b.Title = "third"; }));

        author.BookCount.Should().Be(2);
        await context.SaveChangesAsync();
        author.BookCount.Should().Be(3);
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task WritingAProperty_MarksWhatDependsOnItStale(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode);
        var author = context.Authors.Single();

        author.Name = "renamed";

        author.Label.Should().Be("renamed!");
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task ComputedThatDependsOnAnotherComputed_IsRecomputedToo(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode);
        var author = context.Authors.Include(a => a.Books).Single();
        var books = author.Books;

        foreach (var book in books.ToList())
            books.Remove(book);

        author.BookCount.Should().Be(0);
        author.HasBooks.Should().BeFalse();
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task ReadingTheDependentComputedFirst_StillSeesTheDependencyRecomputed(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode);
        var author = context.Authors.Include(a => a.Books).Single();
        var books = author.Books;

        foreach (var book in books.ToList())
            books.Remove(book);

        // HasBooks is the first thing read: BookCount, which it depends on, is also stale and not read before
        author.HasBooks.Should().BeFalse();
        author.BookCount.Should().Be(0);
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task ComputedThatDependsOnAComputed_IsStaleWhenTheDependencyIs(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode);
        var author = context.Authors.Include(a => a.Books).Single();
        _ = author.Books.Count;
        author.Books.Add(context.CreateProxy<Book>(b => { b.Id = 3; b.Title = "third"; }));

        // Reading the dependent first recalculates both, each one once
        _ = author.HasBooks;
        _ = author.BookCount;

        _logs.Entries.Count(e => e.Message.Contains("Updating value before reading")).Should().Be(2);
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task ARecomputedValueIsNotRecomputedAgainUntilSomethingChanges(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode);
        var author = context.Authors.Include(a => a.Books).Single();
        _ = author.Books.Count;
        author.Books.Add(context.CreateProxy<Book>(b => { b.Id = 3; b.Title = "third"; }));

        _ = author.BookCount;
        _ = author.BookCount;
        _ = author.BookCount;

        _logs.Entries.Count(e => e.Message.Contains("Updating value before reading")).Should().Be(1);
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task UpdatingTheComputeds_ClearsStalenessWithoutSaving(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode);
        var author = context.Authors.Include(a => a.Books).Single();
        _ = author.Books.Count;
        author.Books.Add(context.CreateProxy<Book>(b => { b.Id = 3; b.Title = "third"; }));

        // What a unit of work does before saving: update the computeds, nothing was recalculated by a read
        await context.UpdateComputedsAsync();
        _logs.Entries.Clear();

        author.BookCount.Should().Be(3);
        author.HasBooks.Should().BeTrue();
        _logs.Entries.Should().NotContain(e => e.Message.Contains("Updating value before reading"));
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task ChangesAfterUpdatingTheComputeds_AreStaleAgain(ProxyMode mode)
    {
        await using var context = await CreateContextWithAuthor(mode);
        var author = context.Authors.Include(a => a.Books).Single();
        _ = author.Books.Count;
        await context.UpdateComputedsAsync();

        author.Books.Add(context.CreateProxy<Book>(b => { b.Id = 3; b.Title = "third"; }));

        author.BookCount.Should().Be(3);
    }

    [Theory]
    [InlineData(ProxyMode.LazyLoading)]
    [InlineData(ProxyMode.ChangeTracking)]
    [InlineData(ProxyMode.Both)]
    public async Task RecomputedValuesAreSavedAndNothingIsStaleAfterwards(ProxyMode mode)
    {
        await using (var context = await CreateContextWithAuthor(mode))
        {
            var author = context.Authors.Include(a => a.Books).Single();
            _ = author.Books.Count;
            author.Books.Add(context.CreateProxy<Book>(b => { b.Id = 3; b.Title = "third"; }));
            author.Name = "renamed";
            _ = author.BookCount;
            await context.SaveChangesAsync();

            _logs.Entries.Clear();
            _ = author.BookCount;
            _ = author.Label;
            _logs.Entries.Should().NotContain(e => e.Message.Contains("Updating value before reading"));
        }

        await using var fresh = CreateContext(mode);
        var saved = fresh.Authors.AsNoTracking().Single();
        saved.BookCount.Should().Be(3);
        saved.Label.Should().Be("renamed!");
        saved.HasBooks.Should().BeTrue();
    }

    [Fact]
    public async Task ChangeTrackingProxiesWithoutOriginalValues_FailClearly()
    {
        // UseChangeTrackingProxies alone leaves the strategy ChangingAndChangedNotifications
        var builder = new DbContextOptionsBuilder().UseSqlite(_connection).UseAutoCompute().UseChangeTrackingProxies().UseAutoComputeProxies();
        await using var context = new AuthorContext(builder.Options, changeTracking: false);
        await context.Database.EnsureCreatedAsync();

        var create = () => context.CreateProxy<Author>();

        create.Should().Throw<InvalidOperationException>()
            .WithMessage("*ChangingAndChangedNotifications does not keep original values*ChangingAndChangedNotificationsWithOriginalValues*");
    }

    [Fact]
    public async Task WithoutUseAutoCompute_FailsClearly()
    {
        var builder = new DbContextOptionsBuilder().UseSqlite(_connection).UseLazyLoadingProxies().UseAutoComputeProxies();

        var build = () => new AuthorContext(builder.Options, false).Authors.ToList();

        build.Should().Throw<InvalidOperationException>().WithMessage("*UseAutoComputeProxies needs AutoCompute*UseAutoCompute()*");
    }

    [Fact]
    public async Task WithoutEntityProxies_FailsClearly()
    {
        var builder = new DbContextOptionsBuilder().UseSqlite(_connection).UseAutoCompute().UseAutoComputeProxies();

        var build = () => new AuthorContext(builder.Options, false).Authors.ToList();

        build.Should().Throw<InvalidOperationException>().WithMessage("*UseAutoComputeProxies needs entity proxies*UseLazyLoadingProxies*");
    }

    [Fact]
    public async Task ProxiesTurnedOff_FailClearly()
    {
        // UseLazyLoadingProxies(false) adds the EF Core extension, but creates no proxies
        var builder = new DbContextOptionsBuilder().UseSqlite(_connection).UseAutoCompute().UseLazyLoadingProxies(false).UseAutoComputeProxies();

        var build = () => new AuthorContext(builder.Options, false).Authors.ToList();

        build.Should().Throw<InvalidOperationException>().WithMessage("*UseAutoComputeProxies needs entity proxies*");
    }

    [Fact]
    public async Task TheOrderOfTheCallsDoesNotMatter()
    {
        var builder = new DbContextOptionsBuilder().UseSqlite(_connection).UseAutoComputeProxies().UseAutoCompute().UseLazyLoadingProxies();
        await using var context = new AuthorContext(builder.Options, false);
        await context.Database.EnsureCreatedAsync();

        var tracked = context.CreateProxy<Author>(a => a.Id = 1);

        tracked.Should().NotBeNull();
    }

    [Fact]
    public async Task ComputedMemberThatIsNotVirtual_FailsClearly()
    {
        var builder = new DbContextOptionsBuilder().UseSqlite(_connection).UseAutoCompute().UseLazyLoadingProxies().UseAutoComputeProxies();
        await using var context = new NonVirtualContext(builder.Options);
        await context.Database.EnsureCreatedAsync();

        var create = () => context.CreateProxy<NonVirtualAuthor>();

        create.Should().Throw<InvalidOperationException>().WithMessage("*NonVirtualAuthor.BookCount: the getter must be virtual*");
    }

    [Fact]
    public async Task CollectionThatDoesNotNotify_LogsAnErrorWhenReadButStillReturnsIt()
    {
        var builder = new DbContextOptionsBuilder().UseSqlite(_connection).UseAutoCompute().UseLazyLoadingProxies().UseAutoComputeProxies()
            .UseLoggerFactory(LoggerFactory.Create(b => b.AddProvider(_logs)));
        await using var context = new PlainCollectionContext(builder.Options);
        await context.Database.EnsureCreatedAsync();
        var author = context.CreateProxy<PlainCollectionAuthor>();

        var books = author.Books;

        books.Should().NotBeNull();
        _logs.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error && e.Message.Contains("does not implement INotifyCollectionChanged"));
    }

    [Fact]
    public async Task EntityCreatedWithNew_StillHasItsComputedsUpdatedOnSave()
    {
        await using var context = CreateContext(ProxyMode.LazyLoading);
        await context.Database.EnsureCreatedAsync();
        var author = new Author { Id = 1, Name = "a" };

        context.Add(author);
        await context.SaveChangesAsync();

        author.Label.Should().Be("a!");
    }
}
