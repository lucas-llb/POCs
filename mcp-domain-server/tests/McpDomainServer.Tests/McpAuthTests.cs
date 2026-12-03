using System.Net;
using System.Text.Json;
using McpDomainServer.Tests.Support;

namespace McpDomainServer.Tests;

public class McpAuthTests
{
    [Theory]
    [InlineData("missing")]
    [InlineData("tampered")]
    [InlineData("expired")]
    public async Task Missing_or_invalid_tokens_receive_metadata_challenge(string kind)
    {
        using var factory = new DomainServerFactory(kind == "expired" ? 1 : 300);
        using var http = factory.HttpClient();
        string? token = kind == "missing" ? null : await factory.TokenAsync(http);
        if (kind == "tampered")
        {
            var parts = token!.Split('.');
            parts[2] = (parts[2][0] == 'A' ? "B" : "A") + parts[2][1..];
            token = string.Join('.', parts);
        }
        if (kind == "expired")
            await Task.Delay(TimeSpan.FromSeconds(2));
        using var request = DomainServerFactory.RawCall(token);
        var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Bearer", response.Headers.WwwAuthenticate.ToString());
        Assert.Contains("resource_metadata=\"http://localhost:8080/.well-known/oauth-protected-resource/mcp\"",
            response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task Reader_can_discover_and_read_but_named_write_is_forbidden_without_mutation()
    {
        using var factory = new DomainServerFactory();
        using var http = factory.HttpClient();
        var token = await factory.TokenAsync(http);
        await using var mcp = await DomainServerFactory.ConnectAsync(http, token);
        var tools = await mcp.ListToolsAsync();
        Assert.Equal(["get_order", "list_inventory", "list_orders"], tools.Select(x => x.Name).Order());
        var before = await mcp.CallToolAsync("list_inventory");
        var inventory = DomainServerFactory.Structured<JsonElement>(before);
        Assert.Equal(10, inventory.GetProperty("items")[0].GetProperty("available").GetInt32());
        using var request = DomainServerFactory.RawCall(token);
        var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("insufficient_scope", response.Headers.WwwAuthenticate.ToString());
        Assert.Contains("scope=\"domain:write\"", response.Headers.WwwAuthenticate.ToString());
        var after = await mcp.CallToolAsync("list_inventory");
        DomainServerFactory.Structured<JsonElement>(after);
        Assert.Equal(before.StructuredContent.ToString(), after.StructuredContent.ToString());
    }

    [Fact]
    public async Task Write_scoped_token_can_discover_and_call_create_order()
    {
        using var factory = new DomainServerFactory();
        using var http = factory.HttpClient();
        await using var mcp = await DomainServerFactory.ConnectAsync(http, await factory.TokenAsync(http, "domain:read domain:write"));
        Assert.Contains(await mcp.ListToolsAsync(), x => x.Name == "create_order");
        var result = await mcp.CallToolAsync("create_order", new Dictionary<string, object?> { ["sku"] = "SKU-001", ["quantity"] = 1 });
        Assert.False(result.IsError ?? false);
        Assert.NotNull(result.StructuredContent);
    }
}
