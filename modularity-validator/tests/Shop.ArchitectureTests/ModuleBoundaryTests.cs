using ArchUnitNET.xUnit;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Shop.ArchitectureTests;

public sealed class ModuleBoundaryTests
{
    public static TheoryData<string, string> ModulePairs { get; } = CreateModulePairs();

    [Theory]
    [MemberData(nameof(ModulePairs))]
    public void ModulesMustNotDependOnEachOther(string source, string target)
    {
        Types()
            .That().ResideInNamespaceOrBelow($"Shop.{source}")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceOrBelow($"Shop.{target}"))
            .Because("modules may only collaborate through Shop.Contracts")
            .Check(ArchitectureModel.Production);
    }

    private static TheoryData<string, string> CreateModulePairs()
    {
        var pairs = new TheoryData<string, string>();

        foreach (var source in ArchitectureModel.Modules)
        {
            foreach (var target in ArchitectureModel.Modules)
            {
                if (source != target)
                {
                    pairs.Add(source, target);
                }
            }
        }

        return pairs;
    }
}
