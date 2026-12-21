namespace LLL.AutoCompute;

/// <summary>
/// Creates the analyzer that processes the computed expressions. The default one applies the defaults, then the
/// registered <see cref="IAnalyzerConfigurator"/>s and <c>ConfigureAnalyzer</c> delegates, in that order. A data access
/// integration then adds what depends on its own model (for EF Core, the observed member locator and the entity type
/// resolver, which therefore have the last word on resolving entities).
/// </summary>
public interface IComputedExpressionAnalyzerFactory
{
    ComputedExpressionAnalyzer Create();
}
