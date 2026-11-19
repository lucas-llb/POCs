using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Shop.ArchitectureTests;

/// <summary>
/// Guards against vacuous rules: an empty subject or target set makes NotDependOnAny
/// pass without proving anything.
/// </summary>
public sealed class RuleSanityTests
{
    [Fact]
    public void EveryModuleHasTypesInTheArchitecture()
    {
        foreach (var module in ArchitectureModel.Modules)
        {
            var types = Types()
                .That().ResideInNamespaceOrBelow($"Shop.{module}")
                .GetObjects(ArchitectureModel.Production);

            Assert.NotEmpty(types);
        }
    }

    [Fact]
    public void ContractsHaveTypesInTheArchitecture()
    {
        var contracts = Types()
            .That().ResideInNamespaceOrBelow("Shop.Contracts")
            .GetObjects(ArchitectureModel.Production);

        Assert.NotEmpty(contracts);
    }

    [Theory]
    [InlineData("System.IO")]
    [InlineData("System.Text.Json")]
    [InlineData("System.Net.Http")]
    public void FrameworkDependencyTargetContainsTheExpectedNamespace(string frameworkNamespace)
    {
        var forbiddenFrameworkTypes = Types(includeReferenced: true)
            .That().ResideInNamespaceOrBelow(frameworkNamespace)
            .GetObjects(ArchitectureModel.Production);

        Assert.NotEmpty(forbiddenFrameworkTypes);
    }
}
