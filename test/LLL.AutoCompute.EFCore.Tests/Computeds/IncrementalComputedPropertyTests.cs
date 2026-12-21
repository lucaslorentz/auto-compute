namespace LLL.AutoCompute.EFCore.Tests.Computeds;

public class IncrementalComputedPropertyTests() : PersonComputedsScenarios(
    new PersonDbContextParams { UseIncrementalComputation = true }, useLazyLoadingProxies: false, loadsPets: false);
