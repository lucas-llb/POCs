using Shop.Orders.Domain;

namespace Shop.Catalog.Domain;

/// <summary>
/// Intentional violation: Catalog reaches back into Orders, creating a module cycle
/// together with <see cref="Shop.Orders.Domain.SneakyOrder"/>.
/// </summary>
public sealed class LeakyProduct
{
    public Order? Order { get; set; }
}
