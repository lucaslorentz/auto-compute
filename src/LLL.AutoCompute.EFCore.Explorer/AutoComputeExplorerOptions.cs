using System.Reflection;

namespace LLL.AutoCompute.EFCore.Explorer;

public class AutoComputeExplorerOptions
{
    /// <summary>
    /// Which parameterless methods of the entities the Explorer shows, and runs when asked to. By default only
    /// an overridden <c>ToString()</c> and the ones an expression resolver knows the body of, such as <c>[Expressive]</c> or
    /// <c>[Projectable]</c> methods: those only calculate a value, while another one could do anything.
    /// </summary>
    public Func<MethodInfo, bool>? MethodFilter { get; set; }
}
