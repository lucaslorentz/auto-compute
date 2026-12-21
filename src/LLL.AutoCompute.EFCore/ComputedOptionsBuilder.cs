using LLL.AutoCompute.EFCore.Internal;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore;

public class ComputedOptionsBuilder : IAutoComputeBuilder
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

    /// <inheritdoc cref="IAutoComputeBuilder.ConfigureAnalyzer"/>
    /// <remarks>
    /// The model is cached per context type, so contexts of the same type must configure the analyzer the same way.
    /// </remarks>
    public ComputedOptionsBuilder ConfigureAnalyzer(Action<IServiceProvider, ComputedExpressionAnalyzer> configure)
    {
        _extension.AnalyzerConfigurations.Add(configure);
        return this;
    }

    /// <inheritdoc cref="IAutoComputeBuilder.AddExpressionResolver"/>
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

    IAutoComputeBuilder IAutoComputeBuilder.AddExpressionResolver(IExpressionResolver resolver)
        => AddExpressionResolver(resolver);

    IAutoComputeBuilder IAutoComputeBuilder.ConfigureAnalyzer(Action<IServiceProvider, ComputedExpressionAnalyzer> configure)
        => ConfigureAnalyzer(configure);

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
