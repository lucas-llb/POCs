using System.ComponentModel;
using McpDomainServer.Auth;
using McpDomainServer.Domain;
using Microsoft.AspNetCore.Authorization;
using ModelContextProtocol.Server;

namespace McpDomainServer.Tools;

[McpServerToolType]
public sealed class DomainTools(DomainStore store)
{
    [McpServerTool(Name = "list_inventory", ReadOnly = true, UseStructuredContent = true)]
    [Description("List all inventory SKUs and their currently available units. Requires domain:read.")]
    public InventorySnapshot ListInventory() => store.ListInventory();

    [McpServerTool(Name = "list_orders", ReadOnly = true, UseStructuredContent = true)]
    [Description("List existing single-SKU orders, including their order IDs and quantities. Requires domain:read.")]
    public OrdersSnapshot ListOrders() => store.ListOrders();

    [McpServerTool(Name = "get_order", ReadOnly = true, UseStructuredContent = true)]
    [Description("Get one order by its exact order ID, for example ORD-001. Requires domain:read.")]
    public Order GetOrder([Description("The exact order ID to retrieve, such as ORD-001.")] string orderId) =>
        store.GetOrder(orderId);

    [Authorize(Policy = DemoAuthentication.WritePolicy)]
    [McpServerTool(Name = "create_order", ReadOnly = false, Destructive = true, UseStructuredContent = true)]
    [Description("Create a single-SKU order and atomically decrement stock. Requires domain:read and domain:write; quantity must be positive and stock sufficient.")]
    public Order CreateOrder(
        [Description("The exact inventory SKU, such as SKU-001.")] string sku,
        [Description("The positive integer number of units to order.")] int quantity) => store.CreateOrder(sku, quantity);
}
