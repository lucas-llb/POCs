using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ModelContextProtocol.Client;

namespace McpAgentDemo;

public sealed record ToolDefinition(string Name, string? Description, JsonElement JsonSchema);
public sealed record ToolReply(bool IsError, JsonElement? StructuredContent, JsonElement Content)
{
    public string ToMessage() => JsonSerializer.Serialize(new
        { isError = IsError, structuredContent = StructuredContent, content = Content });
}

// Only this boundary knows OAuth/MCP. No domain types or server references belong in the agent.
public sealed class McpToolBridge : IAsyncDisposable
{
    private readonly AgentOptions options;
    private readonly HttpClient tokenHttp;
    private readonly HttpClient mcpHttp;
    private readonly TimeProvider clock;
    private readonly SemaphoreSlim gate = new(1);
    private DateTimeOffset renewAt = DateTimeOffset.MinValue;
    private McpClient? client;
    private IReadOnlyList<ToolDefinition>? tools;

    public McpToolBridge(AgentOptions options, HttpClient tokenHttp, HttpClient mcpHttp, TimeProvider? clock = null)
    {
        options.Validate();
        if (ReferenceEquals(tokenHttp, mcpHttp))
            throw new ArgumentException("Use separate OAuth and MCP HTTP clients.");
        this.options = options;
        this.tokenHttp = tokenHttp;
        this.mcpHttp = mcpHttp;
        this.clock = clock ?? TimeProvider.System;
    }

    public async Task<IReadOnlyList<ToolDefinition>> DiscoverAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await EnsureConnectedAsync(cancellationToken);
            if (tools is null)
                tools = (await client!.ListToolsAsync(cancellationToken: cancellationToken))
                    .Select(t => new ToolDefinition(t.Name, t.Description, t.JsonSchema.Clone())).ToArray();
            return tools;
        }
        finally { gate.Release(); }
    }

    public async Task<ToolReply> CallAsync(string name, JsonElement arguments, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await EnsureConnectedAsync(cancellationToken);
            var args = arguments.Deserialize<Dictionary<string, object?>>()!;
            // Never retry tools/call: a failed response can conceal an already committed write.
            var result = await client!.CallToolAsync(name, args, cancellationToken: cancellationToken);
            return new ToolReply(result.IsError ?? false, result.StructuredContent?.Clone(),
                JsonSerializer.SerializeToElement(result.Content));
        }
        finally { gate.Release(); }
    }

    private async Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (clock.GetUtcNow() >= renewAt)
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials", ["client_id"] = options.ClientId,
                ["client_secret"] = options.ClientSecret, ["scope"] = "domain:read domain:write",
            });
            using var response = await tokenHttp.PostAsync(options.TokenUrl, form, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"OAuth HTTP {(int)response.StatusCode}.");
            using var json = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken);
            var token = json!.RootElement.GetProperty("access_token").GetString();
            var lifetime = json.RootElement.GetProperty("expires_in").GetInt32();
            if (string.IsNullOrWhiteSpace(token) || lifetime <= 0)
                throw new InvalidOperationException("Invalid OAuth token envelope.");
            mcpHttp.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            renewAt = clock.GetUtcNow().AddSeconds(lifetime - Math.Min(30, lifetime / 2.0));
        }
        client ??= await McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = options.McpUrl,
            TransportMode = HttpTransportMode.StreamableHttp,
        }, mcpHttp, ownsHttpClient: false), cancellationToken: cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (client is not null) await client.DisposeAsync();
        gate.Dispose();
    }
}
