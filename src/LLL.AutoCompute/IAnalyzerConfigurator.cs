namespace LLL.AutoCompute;

/// <summary>
/// Configures the analyzer that processes the computed expressions, for example adding expression modifiers.
/// Registered by type, so it can take dependencies in its constructor and takes part in the key EF Core shares its
/// internal service provider by.
/// </summary>
public interface IAnalyzerConfigurator
{
    void Configure(ComputedExpressionAnalyzer analyzer);
}
