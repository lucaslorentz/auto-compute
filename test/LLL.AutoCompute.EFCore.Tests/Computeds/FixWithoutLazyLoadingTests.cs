using AwesomeAssertions;
using LLL.AutoCompute.EFCore.Metadata.Internal;
using Microsoft.EntityFrameworkCore;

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
}
