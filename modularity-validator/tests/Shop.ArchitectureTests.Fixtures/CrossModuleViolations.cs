using Shop.Catalog.Domain;

namespace Shop.Orders.Domain;

/// <summary>
/// Intentional violation: Orders reaches directly into Catalog, bypassing Shop.Contracts.
/// </summary>
public sealed class SneakyOrder
{
    public Product? Product { get; set; }
}
