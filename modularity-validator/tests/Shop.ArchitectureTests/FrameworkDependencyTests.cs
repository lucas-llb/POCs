using ArchUnitNET.xUnit;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Shop.ArchitectureTests;

public sealed class FrameworkDependencyTests
{
    [Fact]
    public void DomainMustNotDependOnIoSerializationOrHttp()
    {
        Types()
            .That().ResideInNamespaceMatching(ShopNamespaces.Domains)
            .Should().NotDependOnAny(
                Types(includeReferenced: true)
                    .That().ResideInNamespaceMatching(
                        @"^System\.(IO|Text\.Json|Net\.Http)(\..*)?$"))
            .Because("domain logic must stay pure, fast to test, and independent of I/O")
            .Check(ArchitectureModel.Production);
    }
}
