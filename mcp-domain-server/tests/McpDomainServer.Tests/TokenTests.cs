using System.Net;
using System.Text.Json;
using McpDomainServer.Tests.Support;

namespace McpDomainServer.Tests;

public class TokenTests
{
    [Theory]
    [InlineData(null, "domain:read", 3)]
    [InlineData("domain:read domain:write", "domain:read domain:write", 4)]
    public async Task Client_credentials_issue_a_usable_token_with_only_granted_scopes(
        string? scope, string expectedScope, int toolCount)
    {
        using var factory = new DomainServerFactory();
        using var http = factory.HttpClient();
        var response = await http.PostAsync("/oauth/token", DomainServerFactory.Credentials(scope));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Contains("no-cache", response.Headers.Pragma.ToString());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal(expectedScope, root.GetProperty("scope").GetString());
        Assert.Equal("Bearer", root.GetProperty("token_type").GetString());
        Assert.Equal(300, root.GetProperty("expires_in").GetInt32());
        await using var mcp = await DomainServerFactory.ConnectAsync(http, root.GetProperty("access_token").GetString()!);
        Assert.Equal(toolCount, (await mcp.ListToolsAsync()).Count);
    }

    [Theory]
    [InlineData("wrong", "client_credentials", "domain:read", HttpStatusCode.Unauthorized, "invalid_client")]
    [InlineData("dev-client-secret", "password", "domain:read", HttpStatusCode.BadRequest, "unsupported_grant_type")]
    [InlineData("dev-client-secret", "client_credentials", "domain:read-extra", HttpStatusCode.BadRequest, "invalid_scope")]
    public async Task Invalid_token_requests_return_oauth_errors(
        string secret, string grant, string scope, HttpStatusCode status, string error)
    {
        using var factory = new DomainServerFactory();
        using var http = factory.HttpClient();
        var response = await http.PostAsync("/oauth/token", DomainServerFactory.Credentials(scope, secret, grant));
        Assert.Equal(status, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(error, body.RootElement.GetProperty("error").GetString());
    }
}
