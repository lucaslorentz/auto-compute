using LLL.AutoCompute.EFCore.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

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

    public ComputedOptionsBuilder AnalyzerFactory(Func<IServiceProvider, IModel, ComputedExpressionAnalyzer>? factory)
    {
        _extension.AnalyzerFactory = factory;
        return this;
    }

    /// <summary>
    /// Configures the analyzer that processes the computed expressions, for example adding expression modifiers.
    /// The service provider is the one of the context.
    /// </summary>
    public ComputedOptionsBuilder ConfigureAnalyzer(Action<IServiceProvider, ComputedExpressionAnalyzer> configure)
    {
        _extension.AnalyzerConfigurations.Add(configure);
        return this;
    }

    /// <summary>
    /// Registers an <see cref="IExpressionResolver"/>, which turns the member a declaration points to into the
    /// expression that computes the property. Registering the same type twice has no effect.
    /// </summary>
    public ComputedOptionsBuilder AddExpressionResolver<TResolver>() where TResolver : class, IExpressionResolver
    {
        if (!_extension.ResolverTypes.Contains(typeof(TResolver)))
            _extension.ResolverTypes.Add(typeof(TResolver));
        return this;
    }

    /// <summary>Registers, by type, a configuration of the analyzer. Registering the same type twice has no effect.</summary>
    public ComputedOptionsBuilder ConfigureAnalyzer<TConfigure>() where TConfigure : class, IAnalyzerConfigurator
    {
        if (!_extension.AnalyzerConfiguratorTypes.Contains(typeof(TConfigure)))
            _extension.AnalyzerConfiguratorTypes.Add(typeof(TConfigure));
        return this;
    }

    IAutoComputeBuilder IAutoComputeBuilder.AddExpressionResolver<TResolver>() => AddExpressionResolver<TResolver>();

    IAutoComputeBuilder IAutoComputeBuilder.ConfigureAnalyzer<TConfigure>() => ConfigureAnalyzer<TConfigure>();

    IAutoComputeBuilder IAutoComputeBuilder.ConfigureAnalyzer(Action<IServiceProvider, ComputedExpressionAnalyzer> configure) => ConfigureAnalyzer(configure);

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
