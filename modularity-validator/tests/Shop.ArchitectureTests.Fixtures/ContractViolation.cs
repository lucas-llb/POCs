using Shop.Catalog.Domain;

namespace Shop.Contracts;

/// <summary>
/// Intentional violation: a contract depends on a module implementation.
/// </summary>
public sealed class SneakyContract
{
    public Product? Product { get; set; }
}
