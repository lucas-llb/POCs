using System.Text.Json;
using McpDomainServer.Tests.Support;

namespace McpDomainServer.Tests;

public class McpToolTests
{
    [Fact]
    public async Task Discovery_describes_four_tools_and_their_input_schemas()
    {
        using var factory = new DomainServerFactory();
        using var http = factory.HttpClient();
        await using var mcp = await DomainServerFactory.ConnectAsync(http, await factory.TokenAsync(http, "domain:read domain:write"));
        var tools = await mcp.ListToolsAsync();
        Assert.Equal(["create_order", "get_order", "list_inventory", "list_orders"], tools.Select(x => x.Name).Order());
        foreach (var tool in tools)
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            Assert.Equal("object", tool.JsonSchema.GetProperty("type").GetString());
        }
        var create = tools.Single(x => x.Name == "create_order").JsonSchema;
        Assert.Equal("string", create.GetProperty("properties").GetProperty("sku").GetProperty("type").GetString());
        Assert.Equal("integer", create.GetProperty("properties").GetProperty("quantity").GetProperty("type").GetString());
        Assert.Equal(["quantity", "sku"], create.GetProperty("required").EnumerateArray().Select(x => x.GetString()).Order());
        var get = tools.Single(x => x.Name == "get_order").JsonSchema;
        Assert.Equal("string", get.GetProperty("properties").GetProperty("orderId").GetProperty("type").GetString());
    }

    [Fact]
    public async Task Seeded_reads_and_create_get_inventory_roundtrip_persist_state()
    {
        using var factory = new DomainServerFactory();
        using var http = factory.HttpClient();
        await using var mcp = await DomainServerFactory.ConnectAsync(http, await factory.TokenAsync(http, "domain:read domain:write"));
        var inventory = DomainServerFactory.Structured<JsonElement>(await mcp.CallToolAsync("list_inventory"));
        Assert.Equal(10, inventory.GetProperty("items")[0].GetProperty("available").GetInt32());
        Assert.Equal(5, inventory.GetProperty("items")[1].GetProperty("available").GetInt32());
        var orders = DomainServerFactory.Structured<JsonElement>(await mcp.CallToolAsync("list_orders"));
        Assert.Equal("ORD-001", orders.GetProperty("orders")[0].GetProperty("orderId").GetString());
        var created = DomainServerFactory.Structured<JsonElement>(await mcp.CallToolAsync("create_order",
            new Dictionary<string, object?> { ["sku"] = "SKU-001", ["quantity"] = 3 }));
        var id = created.GetProperty("orderId").GetString();
        Assert.NotEqual("ORD-001", id);
        var read = DomainServerFactory.Structured<JsonElement>(await mcp.CallToolAsync("get_order",
            new Dictionary<string, object?> { ["orderId"] = id }));
        Assert.Equal(id, read.GetProperty("orderId").GetString());
        Assert.Equal("SKU-001", read.GetProperty("sku").GetString());
        Assert.Equal(3, read.GetProperty("quantity").GetInt32());
        var after = DomainServerFactory.Structured<JsonElement>(await mcp.CallToolAsync("list_inventory"));
        Assert.Equal(7, after.GetProperty("items")[0].GetProperty("available").GetInt32());
        var all = DomainServerFactory.Structured<JsonElement>(await mcp.CallToolAsync("list_orders"));
        Assert.Equal(2, all.GetProperty("orders").GetArrayLength());
    }

    [Theory]
    [InlineData("UNKNOWN", 1, "Unknown SKU.")]
    [InlineData("SKU-001", 0, "Quantity must be positive.")]
    [InlineData("SKU-001", 11, "Insufficient stock.")]
    public async Task Rejected_orders_are_safe_tool_errors_without_state_change(string sku, int quantity, string error)
    {
        using var factory = new DomainServerFactory();
        using var http = factory.HttpClient();
        await using var mcp = await DomainServerFactory.ConnectAsync(http, await factory.TokenAsync(http, "domain:read domain:write"));
        var beforeInventory = await mcp.CallToolAsync("list_inventory");
        var beforeOrders = await mcp.CallToolAsync("list_orders");
        var result = await mcp.CallToolAsync("create_order", new Dictionary<string, object?> { ["sku"] = sku, ["quantity"] = quantity });
        Assert.True(result.IsError);
        Assert.Contains(error, JsonSerializer.Serialize(result.Content));
        Assert.Equal(beforeInventory.StructuredContent.ToString(), (await mcp.CallToolAsync("list_inventory")).StructuredContent.ToString());
        Assert.Equal(beforeOrders.StructuredContent.ToString(), (await mcp.CallToolAsync("list_orders")).StructuredContent.ToString());
    }

    [Fact]
    public async Task Unknown_order_is_a_safe_tool_error()
    {
        using var factory = new DomainServerFactory();
        using var http = factory.HttpClient();
        await using var mcp = await DomainServerFactory.ConnectAsync(http, await factory.TokenAsync(http));
        var result = await mcp.CallToolAsync("get_order", new Dictionary<string, object?> { ["orderId"] = "missing" });
        Assert.True(result.IsError);
        Assert.Contains("Unknown order.", JsonSerializer.Serialize(result.Content));
    }
}
