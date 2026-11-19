using ArchUnitNET.xUnit;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Shop.ArchitectureTests;

public sealed class ContractIsolationTests
{
    [Fact]
    public void ContractsMustNotDependOnModules()
    {
        Types()
            .That().ResideInNamespaceOrBelow("Shop.Contracts")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceMatching(ShopNamespaces.Modules))
            .Because("contracts are the shared language of the modules and must stay dependency-free")
            .Check(ArchitectureModel.Production);
    }
}
