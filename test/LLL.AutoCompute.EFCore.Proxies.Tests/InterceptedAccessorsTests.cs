using LLL.AutoCompute.EFCore.Proxies.Internal;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Proxies.Tests;

public class InterceptedAccessorsTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public async Task InitializeAsync() => await _connection.OpenAsync();

    public async Task DisposeAsync() => await _connection.DisposeAsync();

    private InterceptedAccessors AccessorsOf<TEntity>()
    {
        var options = new DbContextOptionsBuilder().UseSqlite(_connection).UseAutoCompute().UseLazyLoadingProxies().UseAutoComputeProxies();
        using var context = new AuthorContext(options.Options, changeTracking: false);
        return InterceptedAccessors.For(context.Model.FindEntityType(typeof(TEntity))!);
    }

    [Theory]
    [InlineData("get_Label")]      // computed
    [InlineData("get_BookCount")]  // computed, and read by another computed
    [InlineData("get_HasBooks")]   // computed
    [InlineData("get_Books")]      // collection that computeds depend on
    public void ReadsOfComputedsAndOfObservedCollections_AreIntercepted(string accessor)
        => AccessorsOf<Author>().TryGet(accessor, out _).Should().BeTrue();

    [Theory]
    [InlineData("set_Name")]       // read by Label
    [InlineData("set_BookCount")]  // read by HasBooks
    [InlineData("set_Books")]      // the collection computeds depend on
    public void WritesOfMembersThatComputedsDependOn_AreIntercepted(string accessor)
        => AccessorsOf<Author>().TryGet(accessor, out _).Should().BeTrue();

    [Theory]
    [InlineData("get_Id")]
    [InlineData("set_Id")]
    [InlineData("get_Name")]       // read by a computed, but reading it needs nothing
    [InlineData("set_Label")]      // computed, but nothing depends on it
    [InlineData("set_HasBooks")]
    [InlineData("ToString")]
    [InlineData("GetHashCode")]
    public void EverythingElse_GoesStraightThrough(string accessor)
        => AccessorsOf<Author>().TryGet(accessor, out _).Should().BeFalse();

    [Fact]
    public void AnEntityWithoutComputedsHasNothingToIntercept()
    {
        var accessors = AccessorsOf<Book>();

        accessors.TryGet("get_Title", out _).Should().BeFalse();
        accessors.TryGet("set_Title", out _).Should().BeFalse();
        accessors.TryGet("set_AuthorId", out _).Should().BeFalse();
    }

    [Fact]
    public void ReadsAndWritesHaveTheirOwnAction()
    {
        var accessors = AccessorsOf<Author>();

        accessors.TryGet("get_BookCount", out var read).Should().BeTrue();
        read.Computed.Should().NotBeNull();
        read.WrittenMember.Should().BeNull();

        accessors.TryGet("get_Books", out var collection).Should().BeTrue();
        collection.WatchedCollection.Should().NotBeNull();
        collection.Computed.Should().BeNull();

        accessors.TryGet("set_Name", out var write).Should().BeTrue();
        write.WrittenMember.Should().NotBeNull();
        write.Computed.Should().BeNull();
    }

    [Fact]
    public void TheAccessorsAreBuiltOncePerEntityType()
    {
        var options = new DbContextOptionsBuilder().UseSqlite(_connection).UseAutoCompute().UseLazyLoadingProxies().UseAutoComputeProxies();
        using var context = new AuthorContext(options.Options, changeTracking: false);
        var entityType = context.Model.FindEntityType(typeof(Author))!;

        InterceptedAccessors.For(entityType).Should().BeSameAs(InterceptedAccessors.For(entityType));
    }
}
