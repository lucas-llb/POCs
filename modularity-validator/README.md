# Modularity Validator

**Question:** how do you make module boundaries in .NET executable, so a violation fails CI?

**Answer:** write the boundaries as architecture tests with
[ArchUnitNET](https://github.com/TNG/ArchUnitNET) and run them with `dotnet test`.

**Status:** done, intentionally red · **Stack:** .NET 10, C#, ArchUnitNET 0.13.5, xUnit 2

> **This POC ships red on purpose.** `src/Shop.App/Catalog/Domain/KnownBoundaryViolation.cs` is a
> real boundary violation compiled into the application. `dotnet test` is expected to fail; that
> failure is the proof. Delete the file to see the suite go green.

## Why ArchUnitNET

- Analyzes compiled IL (Mono.Cecil), not just `ProjectReference`s.
- Fluent C# rules, namespace slices and built-in cycle detection.
- Runs with xUnit/NUnit/MSTest; no extra CI infrastructure.
- Free (Apache-2.0) and actively maintained.

Other options: NetArchTest (simpler, but no cycle detection and stale since 2021), NsDepCop
(build-time, XML config, GPL-2.0), NDepend (commercial), or a custom Roslyn analyzer (high cost).

## Design

```mermaid
flowchart LR
    Host[Shop.Host] --> Catalog
    Host --> Orders
    Host --> Payments

    subgraph App[Shop.App — one assembly]
        Catalog[Catalog]
        Orders[Orders]
        Payments[Payments]
        Contracts[Contracts]
    end

    Catalog --> Contracts
    Orders --> Contracts
    Payments --> Contracts
```

All modules live in **one assembly** on purpose: the compiler cannot enforce the boundaries, so
the validator does the work. Modules talk to each other only through `Shop.Contracts`
(`IProductCatalog`, `IPaymentGateway`); `Shop.Host` is the composition root.

### Rules

- Modules must not depend on each other; only on `Shop.Contracts`.
- Contracts must not depend on modules.
- Domain must not depend on Application or Infrastructure.
- Application must not depend on Infrastructure.
- Domain must not use `System.IO`, `System.Text.Json` or `System.Net.Http`.
- Namespaces must be free of cycles.
- Sanity tests ensure rule targets are not empty (an empty target makes a rule pass vacuously).
- A fixture assembly and a committed production violation prove the rules actually fail.

Example rule:

```csharp
Types()
    .That().ResideInNamespaceOrBelow("Shop.Orders")
    .Should().NotDependOnAny(
        Types().That().ResideInNamespaceOrBelow("Shop.Catalog"))
    .Because("modules may only collaborate through Shop.Contracts")
    .Check(ArchitectureModel.Production);
```

## Layout

- `src/Shop.App/` — all modules + contracts (one assembly)
- `src/Shop.Host/` — composition root / demo app
- `tests/Shop.ArchitectureTests/` — the validator
- `tests/Shop.ArchitectureTests.Fixtures/` — deliberate violations for self-tests

## How to run

Prerequisite: .NET 10 SDK.

```powershell
cd modularity-validator
dotnet test
```

`dotnet test` exits with code 1 on purpose:

```text
Failed!  - Failed:     1, Passed:    24, Skipped:     0, Total:    25, Duration: 42 ms

Shop.Catalog.Domain.KnownBoundaryViolation does depend on "Shop.Orders.Domain.Order"
```

To see the green state:

```powershell
Remove-Item src/Shop.App/Catalog/Domain/KnownBoundaryViolation.cs
dotnet test
```

Expected: `25/25` passing in tens of milliseconds after the build. The first run takes a couple
of seconds to discover tests and load the assembly model.

Run the demo application:

```powershell
dotnet run --project src/Shop.Host
```

## Results and takeaways

- The validator catches a real violation in production code, not only in a fixture.
- The fixture self-tests prove the cycle, layering, contract and framework rules can fail too.
- Failures name the rule, the offending type and the forbidden dependency.
- **Limitations:** reflection and `dynamic` dependencies are invisible; rules are C# code (no
  JSON/YAML or built-in SARIF); empty target sets pass unless sanity-checked; the test project
  needs a reference to the code under test.

**Decision:** ArchUnitNET for this POC. Revisit if build-time editor feedback or SARIF output
becomes mandatory, in which case NsDepCop or a custom Roslyn analyzer is the next step.
