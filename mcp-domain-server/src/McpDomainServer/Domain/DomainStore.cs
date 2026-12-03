using ModelContextProtocol;

namespace McpDomainServer.Domain;

public sealed record InventoryItem(string Sku, int Available);
public sealed record Order(string OrderId, string Sku, int Quantity);
public sealed record InventorySnapshot(IReadOnlyList<InventoryItem> Items);
public sealed record OrdersSnapshot(IReadOnlyList<Order> Orders);

public sealed class DomainStore
{
    private readonly object gate = new();
    private readonly Dictionary<string, int> inventory = new(StringComparer.Ordinal)
    {
        ["SKU-001"] = 10,
        ["SKU-002"] = 5,
    };
    private readonly Dictionary<string, Order> orders = new(StringComparer.Ordinal)
    {
        ["ORD-001"] = new("ORD-001", "SKU-002", 1),
    };
    private int nextOrderNumber = 2;

    public InventorySnapshot ListInventory()
    {
        lock (gate)
            return new(Array.AsReadOnly(inventory.Select(item => new InventoryItem(item.Key, item.Value)).ToArray()));
    }

    public OrdersSnapshot ListOrders()
    {
        lock (gate)
            return new(Array.AsReadOnly(orders.Values.ToArray()));
    }

    public Order GetOrder(string orderId)
    {
        lock (gate)
            return orders.TryGetValue(orderId, out var order) ? order : throw new McpException("Unknown order.");
    }

    public Order CreateOrder(string sku, int quantity)
    {
        lock (gate)
        {
            if (quantity <= 0) throw new McpException("Quantity must be positive.");
            if (!inventory.TryGetValue(sku, out var available)) throw new McpException("Unknown SKU.");
            if (quantity > available) throw new McpException("Insufficient stock.");
            var order = new Order($"ORD-{nextOrderNumber++:D3}", sku, quantity);
            inventory[sku] = available - quantity;
            orders.Add(order.OrderId, order);
            return order;
        }
    }
}
