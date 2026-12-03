using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace McpDomainServer.Tests.Support;

public sealed class DomainServerFactory(int tokenLifetimeSeconds = 300) : WebApplicationFactory<Program>
{
    public const string Resource = "http://localhost:8080/mcp";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Auth:TokenLifetimeSeconds"] = tokenLifetimeSeconds.ToString(),
                ["Auth:Issuer"] = "http://localhost:8080",
                ["Auth:Resource"] = Resource,
                ["Logging:LogLevel:Default"] = "Warning",
            }));

    public HttpClient HttpClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("http://localhost:8080"),
    });

    public static FormUrlEncodedContent Credentials(
        string? scope = "domain:read", string secret = "dev-client-secret", string grant = "client_credentials") =>
        new(new Dictionary<string, string>
        {
            ["grant_type"] = grant,
            ["client_id"] = "mcp-demo",
            ["client_secret"] = secret,
        }.Concat(scope is null ? [] : new Dictionary<string, string> { ["scope"] = scope }));

    public async Task<string> TokenAsync(HttpClient http, string? scope = "domain:read")
    {
        using var response = await http.PostAsync("/oauth/token", Credentials(scope));
        response.EnsureSuccessStatusCode();
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return body!.RootElement.GetProperty("access_token").GetString()!;
    }

    public static Task<McpClient> ConnectAsync(HttpClient http, string token)
    {
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(Resource),
            TransportMode = HttpTransportMode.StreamableHttp,
        }, http, ownsHttpClient: false));
    }

    public static HttpRequestMessage RawCall(string? token = null, string name = "create_order")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new
            {
                jsonrpc = "2.0", id = 1, method = "tools/call",
                @params = new { name, arguments = new { sku = "SKU-001", quantity = 2 } },
            }),
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        request.Headers.Add("MCP-Protocol-Version", "2025-11-25");
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    public static T Structured<T>(CallToolResult result)
    {
        // MCP's optional isError flag defaults to false when omitted by the SDK.
        Assert.False(result.IsError ?? false);
        Assert.NotNull(result.StructuredContent);
        return result.StructuredContent.Value.Deserialize<T>(JsonOptions)!;
    }
}
