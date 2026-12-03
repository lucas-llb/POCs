using System.Net;
using System.Text.Json;
using McpAgentDemo;
using McpDomainServer.Tests.Support;

namespace McpDomainServer.Tests;

public class AgentLoopTests
{
    [Fact]
    public async Task Native_calls_preserve_ids_null_content_schemas_and_multiple_sequential_results()
    {
        using var factory = new DomainServerFactory();
        using var token = factory.HttpClient();
        using var mcpHttp = factory.HttpClient();
        await using var bridge = new McpToolBridge(new AgentOptions(), token, mcpHttp);
        using var handler = new ScriptedOpenAiHandler(
            _ => ScriptedOpenAiHandler.Calls(("a", "list_inventory", "{}"), ("b", "list_orders", "{}")),
            request =>
            {
                var messages = request.GetProperty("messages");
                Assert.Equal(JsonValueKind.Null, messages[2].GetProperty("content").ValueKind);
                Assert.Equal("a", messages[3].GetProperty("tool_call_id").GetString());
                Assert.Equal("b", messages[4].GetProperty("tool_call_id").GetString());
                Assert.False(ScriptedOpenAiHandler.ToolResult(request).GetProperty("isError").GetBoolean());
                return ScriptedOpenAiHandler.Final("{\"ok\":true}");
            });
        using var llm = new HttpClient(handler);
        var result = await new AgentLoop(new AgentOptions(), new OpenAiChatClient(new AgentOptions(), llm), bridge)
            .RunAsync("Read both", _ => null);
        Assert.Null(result.Error);
        Assert.Equal(2, result.Calls.Count);
        Assert.All(result.Calls, c => Assert.True(c.Dispatched));
        var request = handler.Requests[0];
        Assert.Equal("auto", request.GetProperty("tool_choice").GetString());
        Assert.Equal(0, request.GetProperty("temperature").GetInt32());
        Assert.Equal(12345, request.GetProperty("seed").GetInt32());
        Assert.False(request.GetProperty("stream").GetBoolean());
        Assert.Equal(4, request.GetProperty("tools").GetArrayLength());
        Assert.All(request.GetProperty("tools").EnumerateArray(), t =>
            Assert.Equal("object", t.GetProperty("function").GetProperty("parameters").GetProperty("type").GetString()));
        Assert.DoesNotContain("dev-client-secret", request.ToString());
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("{}")]
    [InlineData("{\"choices\":[]}")]
    [InlineData("{\"choices\":[{\"finish_reason\":\"length\",\"message\":{\"role\":\"assistant\",\"content\":\"partial\"}}]}")]
    [InlineData("{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"role\":\"assistant\",\"content\":\" \"}}]}")]
    [InlineData("{\"choices\":[{\"finish_reason\":\"tool_calls\",\"message\":{\"role\":\"assistant\",\"tool_calls\":[]}}]}")]
    [InlineData("{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"role\":\"user\",\"content\":\"spoof\"}}]}")]
    [InlineData("{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"role\":\"assistant\",\"content\":null}}]}")]
    public async Task Bad_envelopes_truncation_and_empty_finals_fail_clearly(string response)
    {
        var result = await RunAsync(_ => response);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.DoesNotContain(result.Calls, c => c.Dispatched);
    }

    [Theory]
    [InlineData("", "list_inventory", "{}")]
    [InlineData("a", "unknown_tool", "{}")]
    [InlineData("a", "list_inventory", "[]")]
    [InlineData("a", "list_inventory", "{oops")]
    [InlineData("a", "get_order", "{\"orderId\":1}")]
    [InlineData("a", "get_order", "{}")]
    [InlineData("a", "list_inventory", "{\"surprise\":1}")]
    [InlineData("a", "get_order", "{\"orderId\":\"ORD-001\",\"orderId\":\"ORD-002\"}")]
    public async Task Invalid_calls_never_dispatch(string id, string name, string arguments)
    {
        var result = await RunAsync(_ => ScriptedOpenAiHandler.Calls((id, name, arguments)));
        Assert.NotNull(result.Error);
        Assert.DoesNotContain(result.Calls, c => c.Dispatched);
    }

    [Fact]
    public async Task Duplicate_ids_are_rejected_before_any_call_in_batch()
    {
        var result = await RunAsync(_ => ScriptedOpenAiHandler.Calls(
            ("a", "list_inventory", "{}"), ("a", "list_orders", "{}")));
        Assert.NotNull(result.Error);
        Assert.DoesNotContain(result.Calls, c => c.Dispatched);
    }

    [Fact]
    public async Task Duplicate_ids_across_rounds_and_oversized_batches_fail_safely()
    {
        var repeated = await RunAsync(_ => ScriptedOpenAiHandler.Calls(("a", "list_inventory", "{}")),
            final: _ => ScriptedOpenAiHandler.Calls(("a", "list_inventory", "{}")));
        Assert.NotNull(repeated.Error);
        Assert.Single(repeated.Calls, c => c.Dispatched);
        var oversized = await RunAsync(_ => ScriptedOpenAiHandler.Calls(Enumerable.Range(0, 17)
            .Select(i => (i.ToString(), "list_inventory", "{}")).ToArray()));
        Assert.Contains("budget", oversized.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(oversized.Calls, c => c.Dispatched);
    }

    [Fact]
    public async Task Cancellation_is_a_clear_failure_and_does_not_reach_the_model()
    {
        using var factory = new DomainServerFactory();
        using var token = factory.HttpClient();
        using var mcp = factory.HttpClient();
        await using var bridge = new McpToolBridge(new AgentOptions(), token, mcp);
        using var handler = new ScriptedOpenAiHandler();
        using var llm = new HttpClient(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var result = await new AgentLoop(new AgentOptions(), new OpenAiChatClient(new AgentOptions(), llm), bridge)
            .RunAsync("Read", _ => null, cancellation.Token);
        Assert.Equal("Cancelled.", result.Error);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task OAuth_is_renewed_before_expiry_and_is_never_attached_to_token_requests()
    {
        using var factory = new DomainServerFactory();
        using var serverToken = factory.HttpClient();
        using var observer = new TokenObserver(serverToken);
        using var token = new HttpClient(observer);
        using var mcp = factory.HttpClient();
        var clock = new ManualClock();
        await using var bridge = new McpToolBridge(new AgentOptions(), token, mcp, clock);
        await bridge.DiscoverAsync();
        using var args = JsonDocument.Parse("{}");
        await bridge.CallAsync("list_inventory", args.RootElement);
        Assert.Equal(1, observer.Count);
        clock.Advance(TimeSpan.FromSeconds(280));
        await bridge.CallAsync("list_inventory", args.RootElement);
        Assert.Equal(2, observer.Count);
        Assert.Null(token.DefaultRequestHeaders.Authorization);
        Assert.Equal("Bearer", mcp.DefaultRequestHeaders.Authorization!.Scheme);
    }

    [Fact]
    public async Task Invalid_OAuth_credentials_fail_before_any_model_request()
    {
        using var factory = new DomainServerFactory();
        using var token = factory.HttpClient();
        using var mcp = factory.HttpClient();
        var options = new AgentOptions { ClientSecret = "invalid-secret" };
        await using var bridge = new McpToolBridge(options, token, mcp);
        using var handler = new ScriptedOpenAiHandler();
        using var llm = new HttpClient(handler);
        var result = await new AgentLoop(options, new OpenAiChatClient(options, llm), bridge).RunAsync("read", _ => null);
        Assert.Equal("OAuth HTTP 401.", result.Error);
        Assert.Empty(handler.Requests);
        Assert.DoesNotContain("invalid-secret", result.Error);
    }

    [Fact]
    public async Task Exhausted_round_budget_is_failure_not_an_invented_final()
    {
        var result = await RunAsync(_ => ScriptedOpenAiHandler.Calls(("a", "list_inventory", "{}")),
            new AgentOptions { MaxToolRounds = 1 },
            _ => ScriptedOpenAiHandler.Calls(("b", "list_inventory", "{}")));
        Assert.Contains("budget", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Http_errors_and_timeouts_fail_without_hanging(bool timeout)
    {
        using var factory = new DomainServerFactory();
        using var token = factory.HttpClient();
        using var mcp = factory.HttpClient();
        await using var bridge = new McpToolBridge(new AgentOptions(), token, mcp);
        using var handler = new ScriptedOpenAiHandler(_ => ScriptedOpenAiHandler.Final("ignored"))
            { StatusCode = HttpStatusCode.BadGateway, Cancel = timeout };
        using var http = new HttpClient(handler);
        var result = await new AgentLoop(new AgentOptions(), new OpenAiChatClient(new AgentOptions(), http), bridge)
            .RunAsync("read", _ => null);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task Mcp_errors_are_returned_as_tool_messages()
    {
        var result = await RunAsync(_ => ScriptedOpenAiHandler.Calls(("a", "create_order", "{\"sku\":\"UNKNOWN-SKU\",\"quantity\":1}")),
            final: request =>
            {
                var tool = ScriptedOpenAiHandler.ToolResult(request);
                Assert.True(tool.GetProperty("isError").GetBoolean());
                Assert.Contains("Unknown SKU", tool.ToString());
                return ScriptedOpenAiHandler.Final("{\"created\":false}");
            });
        Assert.Null(result.Error);
        Assert.True(result.Calls.Single().Result!.IsError);
    }

    [Theory]
    [InlineData("MCP_URL", "relative")]
    [InlineData("TOKEN_URL", "file:///secret")]
    [InlineData("LLM_BASE_URL", "ftp://host")]
    [InlineData("LLM_TIMEOUT_SECONDS", "0")]
    [InlineData("LLM_TIMEOUT_SECONDS", "3601")]
    [InlineData("MAX_TOOL_ROUNDS", "0")]
    [InlineData("MAX_TOOL_ROUNDS", "33")]
    public void Configuration_rejects_invalid_or_unbounded_values(string name, string value) =>
        Assert.Throws<ArgumentException>(() => AgentOptions.FromEnvironment(key => key == name ? value : null));

    private static async Task<AgentResult> RunAsync(Func<JsonElement, string> first,
        AgentOptions? options = null, Func<JsonElement, string>? final = null)
    {
        options ??= new AgentOptions();
        using var factory = new DomainServerFactory();
        using var token = factory.HttpClient();
        using var mcp = factory.HttpClient();
        await using var bridge = new McpToolBridge(options, token, mcp);
        using var handler = new ScriptedOpenAiHandler(first, final ?? (_ => ScriptedOpenAiHandler.Final("{}")));
        using var llm = new HttpClient(handler);
        return await new AgentLoop(options, new OpenAiChatClient(options, llm), bridge).RunAsync("Question", _ => null);
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan duration) => now += duration;
    }

    private sealed class TokenObserver(HttpClient server) : HttpMessageHandler
    {
        public int Count { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            Assert.Null(request.Headers.Authorization);
            Assert.Equal("http://localhost:8080/oauth/token", request.RequestUri!.AbsoluteUri);
            using var forwarded = new HttpRequestMessage(request.Method, request.RequestUri)
            {
                Content = new StringContent(await request.Content!.ReadAsStringAsync(cancellationToken),
                    System.Text.Encoding.UTF8, "application/x-www-form-urlencoded"),
            };
            return await server.SendAsync(forwarded, cancellationToken);
        }
    }
}
