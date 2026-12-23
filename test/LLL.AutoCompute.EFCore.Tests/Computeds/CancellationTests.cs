using System.Data.Common;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace LLL.AutoCompute.EFCore.Tests;

public class CancellationTests : IAsyncLifetime
{
    private readonly CancellationTokenSource _cancellation = new();
    private readonly CommandTokens _commands = new();
    private SqliteConnection _connection = default!;
    private ModelDbContext _context = default!;

    public async Task InitializeAsync()
    {
        _connection = await TestDb.Open();

        var options = new DbContextOptionsBuilder<ModelDbContext>(TestDb.Options<ModelDbContext>(_connection))
            .AddInterceptors(_commands)
            .Options;

        _context = new ModelDbContext(options, modelBuilder =>
        {
            modelBuilder.Entity<Blog>().ComputedProperty(b => b.PostCount, b => b.Posts.Count);
            modelBuilder.Entity<Post>();
        });
        await _context.Database.EnsureCreatedAsync();

        _context.Add(new Blog { Id = 1 });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // The blog is not loaded, so updating its post count needs to query it
        _context.Add(new Post { Id = 1, BlogId = 1 });
        _commands.Tokens.Clear();
    }

    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
        _cancellation.Dispose();
    }

    [Fact]
    public async Task TestTokenReachesEveryCommandOfSaveChanges()
    {
        await _context.SaveChangesAsync(_cancellation.Token);

        _commands.Tokens.Should().NotBeEmpty().And.OnlyContain(token => token == _cancellation.Token);
    }

    [Fact]
    public async Task TestCancellingWhileUpdatingComputedsIsNotWrapped()
    {
        _commands.OnCommand = _cancellation.Cancel;

        var save = () => _context.SaveChangesAsync(_cancellation.Token);

        await save.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task TestUpdateComputedsObservesTheToken()
    {
        await _cancellation.CancelAsync();

        var update = () => _context.UpdateComputedsAsync(_cancellation.Token);

        await update.Should().ThrowAsync<OperationCanceledException>();
    }

    private class CommandTokens : DbCommandInterceptor
    {
        public List<CancellationToken> Tokens { get; } = [];
        public Action? OnCommand { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Tokens.Add(cancellationToken);
            OnCommand?.Invoke();
            return ValueTask.FromResult(result);
        }
    }

    public class Blog
    {
        public int Id { get; set; }
        public int PostCount { get; set; }
        public virtual List<Post> Posts { get; set; } = [];
    }

    public class Post
    {
        public int Id { get; set; }
        public int BlogId { get; set; }
        public virtual Blog? Blog { get; set; }
    }
}
