using ArchUnitNET.xUnit;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Shop.ArchitectureTests;

public sealed class LayerDependencyTests
{
    public static IEnumerable<object[]> ModuleNames =>
        ArchitectureModel.Modules.Select(module => new object[] { module });

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void DomainMustNotDependOnApplicationOrInfrastructure(string module)
    {
        Types()
            .That().ResideInNamespaceOrBelow($"Shop.{module}.Domain")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceMatching(
                    $@"^Shop\.{module}\.(Application|Infrastructure)(\..*)?$"))
            .Because("domain logic must not know about use cases or technology")
            .Check(ArchitectureModel.Production);
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void ApplicationMustNotDependOnInfrastructure(string module)
    {
        Types()
            .That().ResideInNamespaceOrBelow($"Shop.{module}.Application")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceOrBelow($"Shop.{module}.Infrastructure"))
            .Because("use cases depend on ports, not on adapters")
            .Check(ArchitectureModel.Production);
    }
}
