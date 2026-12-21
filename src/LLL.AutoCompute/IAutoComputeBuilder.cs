namespace LLL.AutoCompute;

/// <summary>
/// The configuration of Auto Compute that does not depend on EF Core, so integrations with expression libraries
/// only need the core package. Implemented by the options builder of <c>UseAutoCompute</c>.
/// </summary>
public interface IAutoComputeBuilder
{
    /// <summary>Registers a resolver by type. Registering the same type twice has no effect.</summary>
    IAutoComputeBuilder AddExpressionResolver<TResolver>() where TResolver : class, IExpressionResolver;

    /// <summary>Registers, by type, a configuration of the analyzer. Registering the same type twice has no effect.</summary>
    IAutoComputeBuilder ConfigureAnalyzer<TConfigure>() where TConfigure : class, IAnalyzerConfigurator;

    /// <summary>
    /// Configures the analyzer with a delegate, with the service provider of the context. Unlike the registration by
    /// type, a delegate cannot take part in the key EF Core shares its internal service provider by.
    /// </summary>
    IAutoComputeBuilder ConfigureAnalyzer(Action<IServiceProvider, ComputedExpressionAnalyzer> configure);
}
