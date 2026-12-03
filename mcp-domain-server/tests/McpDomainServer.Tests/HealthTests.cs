using System.Net;
using System.Text.Json;
using McpDomainServer.Tests.Support;

namespace McpDomainServer.Tests;

public class HealthTests
{
    [Fact]
    public async Task Anonymous_health_reports_ok()
    {
        using var factory = new DomainServerFactory();
        using var http = factory.HttpClient();
        var response = await http.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("{\"status\":\"ok\"}", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Anonymous_metadata_advertises_configured_resource_and_scopes()
    {
        using var factory = new DomainServerFactory();
        using var http = factory.HttpClient();
        var response = await http.GetAsync("/.well-known/oauth-protected-resource/mcp");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal(DomainServerFactory.Resource, root.GetProperty("resource").GetString());
        Assert.Equal("http://localhost:8080", root.GetProperty("authorization_servers")[0].GetString());
        Assert.Equal(["domain:read", "domain:write"],
            root.GetProperty("scopes_supported").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("header", root.GetProperty("bearer_methods_supported")[0].GetString());
    }
}
