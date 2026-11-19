using ArchUnitNET.Domain;
using ArchUnitNET.Loader;

namespace Shop.ArchitectureTests;

internal static class ArchitectureModel
{
    public static readonly IReadOnlyList<string> Modules = ["Catalog", "Orders", "Payments"];

    /// <summary>
    /// The real application: all modules live in a single assembly, so module and layer
    /// boundaries are conventions that the compiler cannot enforce. The framework assemblies
    /// are loaded explicitly so the framework-purity rule has concrete targets even when no
    /// production type references them yet.
    /// </summary>
    public static Architecture Production { get; } = new ArchLoader()
        .LoadAssemblies(
            typeof(Shop.Contracts.IProductCatalog).Assembly,
            typeof(System.Text.Json.JsonSerializer).Assembly,
            typeof(System.Net.Http.HttpClient).Assembly)
        .Build();

    /// <summary>
    /// The production architecture plus a fixture assembly containing deliberate violations.
    /// Used to prove that the rules fail when they should instead of being vacuously green.
    /// </summary>
    public static Architecture WithKnownViolations { get; } = new ArchLoader()
        .LoadAssemblies(
            typeof(Shop.Contracts.IProductCatalog).Assembly,
            typeof(System.Text.Json.JsonSerializer).Assembly,
            typeof(System.Net.Http.HttpClient).Assembly,
            typeof(Shop.ArchitectureTests.Fixtures.Anchor).Assembly)
        .Build();
}
