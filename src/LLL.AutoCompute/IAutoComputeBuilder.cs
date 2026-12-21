namespace LLL.AutoCompute;

/// <summary>
/// The part of the AutoCompute configuration that does not depend on a data access library, so integration packages
/// can extend it without depending on one.
/// </summary>
/// <remarks>
/// Implementations return their own type from these methods, so calls can be chained. Extensions should keep that
/// type too: declare them generic and return the builder they received, as in
/// <c>public static TBuilder AddX&lt;TBuilder&gt;(this TBuilder builder) where TBuilder : IAutoComputeBuilder</c>.
/// </remarks>
public interface IAutoComputeBuilder
{
    /// <summary>
    /// Configures the analyzer that processes the computed expressions, for example adding expression modifiers.
    /// Runs when the model is built, with the services of the context.
    /// </summary>
    IAutoComputeBuilder ConfigureAnalyzer(Action<IServiceProvider, ComputedExpressionAnalyzer> configure);
}
