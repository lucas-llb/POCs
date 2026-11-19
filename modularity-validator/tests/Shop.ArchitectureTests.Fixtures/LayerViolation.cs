using Shop.Orders.Infrastructure;

namespace Shop.Orders.Domain;

/// <summary>
/// Intentional violation: the domain layer depends on an infrastructure adapter.
/// </summary>
public sealed class SneakyInfrastructureUser
{
    public InMemoryOrderRepository? Repository { get; set; }
}
