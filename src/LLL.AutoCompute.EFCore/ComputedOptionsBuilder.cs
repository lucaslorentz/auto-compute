using LLL.AutoCompute.EFCore.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore;

public class ComputedOptionsBuilder
{
    private readonly ComputedOptionsExtension _extension;
    private readonly DbContextOptionsBuilder _optionsBuilder;
    private bool _enableUpdateComputedsOnSave = true;
    private bool _enableNotifyObserversOnSave = true;
    private bool _enableMigrationBackfill = false;

    public ComputedOptionsBuilder(DbContextOptionsBuilder optionsBuilder)
    {
        _extension = optionsBuilder.Options.FindExtension<ComputedOptionsExtension>()
            ?? new ComputedOptionsExtension();

        _optionsBuilder = optionsBuilder;
    }

    public ComputedOptionsBuilder AnalyzerFactory(Func<IServiceProvider, IModel, ComputedExpressionAnalyzer>? factory)
    {
        _extension.AnalyzerFactory = factory;
        return this;
    }

    public ComputedOptionsBuilder ConfigureAnalyzer(Action<IServiceProvider, IModel, ComputedExpressionAnalyzer> configuration)
    {
        _extension.AnalyzerConfigurations.Add(configuration);
        return this;
    }

    /// <summary>
    /// Registers an <see cref="IExpressionResolver"/>, which turns the member a declaration points to into the
    /// expression that computes the property. Registering the same type twice has no effect.
    /// </summary>
    public ComputedOptionsBuilder AddExpressionResolver(IExpressionResolver resolver)
    {
        if (_extension.ExpressionResolvers.All(r => r.GetType() != resolver.GetType()))
            _extension.ExpressionResolvers.Add(resolver);
        return this;
    }

    public ComputedOptionsBuilder EnableUpdateComputedsOnSave(bool enable)
    {
        _enableUpdateComputedsOnSave = enable;
        return this;
    }

    public ComputedOptionsBuilder EnableNotifyObserversOnSave(bool enable)
    {
        _enableNotifyObserversOnSave = enable;
        return this;
    }

    public ComputedOptionsBuilder EnableBackfillInMigrations(bool enable = true)
    {
        _enableMigrationBackfill = enable;
        return this;
    }

    internal ComputedOptionsExtension Build()
    {
        _extension.EnableBackfillInMigrations = _enableMigrationBackfill;
        var interceptors = new List<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>
        {
            new ComputedSaveChangesInterceptor(_enableUpdateComputedsOnSave, _enableNotifyObserversOnSave)
        };
        if (_enableMigrationBackfill && EF.IsDesignTime)
            interceptors.Add(new SqlCaptureInterceptor());
        _optionsBuilder.AddInterceptors(interceptors);
        return _extension;
    }
}
