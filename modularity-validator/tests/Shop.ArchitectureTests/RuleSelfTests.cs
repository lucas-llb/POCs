using ArchUnitNET.xUnit;
using Xunit;
using Xunit.Abstractions;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Shop.ArchitectureTests;

/// <summary>
/// These tests run the same rules against a fixture assembly with known violations.
/// A green architecture test only proves something if the rule can actually fail.
/// </summary>
public sealed class RuleSelfTests
{
    private readonly ITestOutputHelper _output;

    public RuleSelfTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void BoundaryRuleDetectsKnownViolation()
    {
        var rule = Types()
            .That().ResideInNamespaceOrBelow("Shop.Orders")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceOrBelow("Shop.Catalog"));

        var exception = Assert.Throws<FailedArchRuleException>(
            () => rule.Check(ArchitectureModel.WithKnownViolations));

        _output.WriteLine(exception.Message);
        Assert.Contains("SneakyOrder", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Shop.Catalog.Domain.Product", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LayerRuleDetectsKnownViolation()
    {
        var rule = Types()
            .That().ResideInNamespaceOrBelow("Shop.Orders.Domain")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceOrBelow("Shop.Orders.Infrastructure"));

        var exception = Assert.Throws<FailedArchRuleException>(
            () => rule.Check(ArchitectureModel.WithKnownViolations));

        _output.WriteLine(exception.Message);
        Assert.Contains("SneakyInfrastructureUser", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ContractRuleDetectsKnownViolation()
    {
        var rule = Types()
            .That().ResideInNamespaceOrBelow("Shop.Contracts")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceMatching(ShopNamespaces.Modules));

        var exception = Assert.Throws<FailedArchRuleException>(
            () => rule.Check(ArchitectureModel.WithKnownViolations));

        _output.WriteLine(exception.Message);
        Assert.Contains("SneakyContract", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CycleRuleDetectsKnownViolation()
    {
        var rule = ArchUnitNET.Fluent.Slices.SliceRuleDefinition.Slices()
            .Matching("Shop.(**)")
            .Should().BeFreeOfCycles();

        var exception = Assert.Throws<FailedArchRuleException>(
            () => rule.Check(ArchitectureModel.WithKnownViolations));

        _output.WriteLine(exception.Message);
        Assert.Contains("Cycle found", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Catalog", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Orders", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FrameworkRuleDetectsKnownViolation()
    {
        var rule = Types()
            .That().ResideInNamespaceMatching(ShopNamespaces.Domains)
            .Should().NotDependOnAny(
                Types(includeReferenced: true)
                    .That().ResideInNamespaceMatching(
                        @"^System\.(IO|Text\.Json|Net\.Http)(\..*)?$"));

        var exception = Assert.Throws<FailedArchRuleException>(
            () => rule.Check(ArchitectureModel.WithKnownViolations));

        _output.WriteLine(exception.Message);
        Assert.Contains("SneakyJsonUser", exception.Message, StringComparison.Ordinal);
    }
}
