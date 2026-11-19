using ArchUnitNET.Fluent.Slices;
using ArchUnitNET.xUnit;
using Xunit;

namespace Shop.ArchitectureTests;

public sealed class CycleTests
{
    [Fact]
    public void NamespacesMustBeFreeOfCycles()
    {
        SliceRuleDefinition.Slices()
            .Matching("Shop.(**)")
            .Should().BeFreeOfCycles()
            .Check(ArchitectureModel.Production);
    }
}
