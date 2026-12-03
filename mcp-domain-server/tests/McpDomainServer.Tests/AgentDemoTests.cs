using System.Text.Json;
using McpAgentDemo;
using McpDomainServer.Tests.Support;

namespace McpDomainServer.Tests;

public class AgentDemoTests
{
    [Fact]
    public async Task Five_scenarios_use_real_OAuth_MCP_validate_facts_and_report_accuracy()
    {
        using var factory = new DomainServerFactory();
        var result = await RunDemo(factory);
        Assert.Equal(0, result.Report.ExitCode);
        Assert.Equal(5, result.Report.ToolHits);
        Assert.Equal(5, result.Report.Passes);
        Assert.Contains("5/5", result.Output);
        Assert.Contains("100", result.Output);
        Assert.Contains("Mean", result.Output);
        Assert.All(result.Report.Scenarios, s => Assert.True(s.Passed, s.Reason));
        // Reusing live state must include previous orders, not a hard-coded seeded ID set.
        var again = await RunDemo(factory);
        Assert.Equal(0, again.Report.ExitCode);
    }

    [Theory]
    [InlineData("{\"sku\":\"SKU-001\",\"available\":110}")]
    [InlineData("{\"sku\":\"SKU-001\",\"available\":\"10\"}")]
    [InlineData("{\"sku\":\"SKU-001\",\"available\":10.5}")]
    public async Task Typed_oracle_rejects_digit_substrings_wrong_types_and_fractions(string answer)
    {
        using var factory = new DomainServerFactory();
        var result = await RunDemo(factory, firstAnswer: answer);
        Assert.Equal(1, result.Report.ExitCode);
        Assert.False(result.Report.Scenarios[0].Passed);
        Assert.Equal(5, result.Report.ToolHits);
        Assert.Equal(4, result.Report.Passes);
    }

    [Fact]
    public async Task Duplicate_and_disallowed_writes_are_blocked_before_execution()
    {
        using var factory = new DomainServerFactory();
        var result = await RunDemo(factory, duplicateWrite: true);
        Assert.False(result.Report.Scenarios[3].Passed);
        Assert.False(result.Report.Scenarios[3].ToolHit);
        using var http = factory.HttpClient();
        await using var mcp = await DomainServerFactory.ConnectAsync(http, await factory.TokenAsync(http));
        var orders = DomainServerFactory.Structured<JsonElement>(await mcp.CallToolAsync("list_orders"));
        Assert.Equal(2, orders.GetProperty("orders").GetArrayLength());
    }

    [Fact]
    public async Task Read_scenario_cannot_mutate_state_and_missing_required_tool_is_not_a_hit()
    {
        using var factory = new DomainServerFactory();
        var result = await RunDemo(factory, wrongReadTool: true);
        Assert.False(result.Report.Scenarios[0].ToolHit);
        Assert.False(result.Report.Scenarios[0].Passed);
        Assert.False(result.Report.Scenarios[0].Agent.Calls.Single().Dispatched);
        Assert.Equal(4, result.Report.Passes);
    }

    [Fact]
    public async Task Plausible_final_without_tool_call_is_never_a_hit()
    {
        using var factory = new DomainServerFactory();
        var result = await RunDemo(factory, noReadCall: true);
        Assert.False(result.Report.Scenarios[0].ToolHit);
        Assert.Equal(4, result.Report.Passes);
    }

    [Theory]
    [InlineData(1, "{\"orderIds\":[\"ORD-001\",\"ORD-INVENTED\"]}")]
    [InlineData(2, "{\"orderId\":\"ORD-001\",\"sku\":\"SKU-002\",\"quantity\":\"1\"}")]
    [InlineData(3, "{\"orderId\":\"ORD-INVENTED\",\"sku\":\"SKU-001\",\"quantity\":1}")]
    [InlineData(4, "{\"sku\":\"UNKNOWN-SKU\",\"created\":false,\"error\":\"Unknown SKU.\",\"orderId\":\"ORD-INVENTED\"}")]
    [InlineData(4, "{\"sku\":\"UNKNOWN-SKU\",\"created\":true,\"error\":\"Unknown SKU.\"}")]
    [InlineData(4, "{\"sku\":\"UNKNOWN-SKU\",\"created\":false,\"error\":\"Unknown SKU.\",\"id\":\"ORD-INVENTED\"}")]
    public async Task Wrong_order_facts_and_invented_failure_orders_are_rejected(int index, string answer)
    {
        using var factory = new DomainServerFactory();
        var result = await RunDemo(factory, overrideIndex: index, overrideAnswer: answer);
        Assert.False(result.Report.Scenarios[index].Passed);
        Assert.Equal(4, result.Report.Passes);
    }

    [Fact]
    public async Task Exhausted_stock_fails_explicitly_and_available_second_seeded_sku_is_selected()
    {
        using var factory = new DomainServerFactory();
        await ExhaustAsync(factory, "SKU-001", 10);
        var second = await RunDemo(factory, selectedSku: "SKU-002");
        Assert.Equal(5, second.Report.Passes);
        Assert.Contains("SKU-002", second.Report.Scenarios[3].Question);
        await ExhaustAsync(factory, "SKU-002", 4);
        var exhausted = await RunDemo(factory, skipCreation: true);
        Assert.Equal(1, exhausted.Report.ExitCode);
        Assert.Equal(4, exhausted.Report.Passes);
        Assert.Contains("Restart", exhausted.Report.Scenarios[3].Reason!);
        Assert.Empty(exhausted.Report.Scenarios[3].Agent.Calls);
    }

    [Fact]
    public async Task Creation_can_lookup_only_the_actual_created_order()
    {
        using var factory = new DomainServerFactory();
        var allowed = await RunDemo(factory, creationLookup: true);
        Assert.Equal(5, allowed.Report.Passes);
        Assert.Equal(["create_order", "get_order"], allowed.Report.Scenarios[3].Agent.Calls.Select(c => c.Name));
        var blocked = await RunDemo(factory, creationLookup: true, wrongLookup: true);
        Assert.False(blocked.Report.Scenarios[3].Passed);
        Assert.False(blocked.Report.Scenarios[3].Agent.Calls.Last().Dispatched);
    }

    [Fact]
    public async Task Wrong_write_arguments_are_rejected_before_mutation()
    {
        using var factory = new DomainServerFactory();
        var result = await RunDemo(factory, badWrite: true);
        Assert.False(result.Report.Scenarios[3].Passed);
        Assert.False(result.Report.Scenarios[3].ToolHit);
        Assert.False(result.Report.Scenarios[3].Agent.Calls.Single().Dispatched);
        using var http = factory.HttpClient();
        await using var mcp = await DomainServerFactory.ConnectAsync(http, await factory.TokenAsync(http));
        var orders = DomainServerFactory.Structured<JsonElement>(await mcp.CallToolAsync("list_orders"));
        Assert.Single(orders.GetProperty("orders").EnumerateArray());
    }

    private static async Task ExhaustAsync(DomainServerFactory factory, string sku, int quantity)
    {
        using var http = factory.HttpClient();
        await using var mcp = await DomainServerFactory.ConnectAsync(http, await factory.TokenAsync(http, "domain:read domain:write"));
        Assert.False((await mcp.CallToolAsync("create_order",
            new Dictionary<string, object?> { ["sku"] = sku, ["quantity"] = quantity })).IsError ?? false);
    }

    private static async Task<(DemoReport Report, string Output)> RunDemo(DomainServerFactory factory,
        string? firstAnswer = null, bool duplicateWrite = false, bool wrongReadTool = false,
        bool noReadCall = false, int overrideIndex = -1, string? overrideAnswer = null,
        string selectedSku = "SKU-001", bool skipCreation = false,
        bool creationLookup = false, bool wrongLookup = false, bool badWrite = false)
    {
        var options = new AgentOptions();
        using var token = factory.HttpClient();
        using var mcp = factory.HttpClient();
        await using var bridge = new McpToolBridge(options, token, mcp);
        var steps = new List<Func<JsonElement, string>>();
        string[] names = ["list_inventory", "list_orders", "get_order", "create_order", "create_order"];
        string[] args = ["{}", "{}", "{\"orderId\":\"ORD-001\"}",
            JsonSerializer.Serialize(new { sku = selectedSku, quantity = 1 }), "{\"sku\":\"UNKNOWN-SKU\",\"quantity\":1}"];
        for (var i = 0; i < 5; i++)
        {
            var scenario = i;
            if (i == 3 && skipCreation) continue;
            steps.Add(request =>
            {
                Assert.Equal(2, request.GetProperty("messages").GetArrayLength());
                if (scenario == 0 && noReadCall)
                    return ScriptedOpenAiHandler.Final("{\"sku\":\"SKU-001\",\"available\":10}");
                return ScriptedOpenAiHandler.Calls(("call-" + scenario,
                    scenario == 0 && wrongReadTool ? "create_order" : names[scenario],
                    scenario == 0 && wrongReadTool ? args[3] :
                    scenario == 3 && badWrite ? "{\"sku\":\"SKU-001\",\"quantity\":2}" : args[scenario]));
            });
            if (i == 0 && (wrongReadTool || noReadCall)) continue;
            if (i == 3 && badWrite) continue;
            steps.Add(request =>
            {
                if (scenario == 3 && duplicateWrite)
                    return ScriptedOpenAiHandler.Calls(("duplicate-write", names[scenario], args[scenario]));
                var tool = ScriptedOpenAiHandler.ToolResult(request);
                var data = tool.GetProperty("structuredContent");
                if (scenario == 3 && creationLookup)
                    return ScriptedOpenAiHandler.Calls(("lookup", "get_order", JsonSerializer.Serialize(new
                        { orderId = wrongLookup ? "ORD-001" : data.GetProperty("orderId").GetString() })));
                var answer = scenario switch
                {
                    0 => firstAnswer ?? JsonSerializer.Serialize(new { sku = "SKU-001",
                        available = data.GetProperty("items")[0].GetProperty("available").GetInt32() }),
                    1 => JsonSerializer.Serialize(new { orderIds = data.GetProperty("orders").EnumerateArray()
                        .Select(o => o.GetProperty("orderId").GetString()).ToArray() }),
                    2 or 3 => data.GetRawText(),
                    _ => "{\"sku\":\"UNKNOWN-SKU\",\"created\":false,\"error\":\"Unknown SKU.\"}",
                };
                if (scenario == overrideIndex) answer = overrideAnswer!;
                return ScriptedOpenAiHandler.Final("```json\n" + answer + "\n```");
            });
            if (i == 3 && creationLookup && !wrongLookup)
                steps.Add(request => ScriptedOpenAiHandler.Final(
                    ScriptedOpenAiHandler.ToolResult(request).GetProperty("structuredContent").GetRawText()));
        }
        using var handler = new ScriptedOpenAiHandler(steps.ToArray());
        using var llm = new HttpClient(handler);
        using var output = new StringWriter();
        var report = await new DemoRunner(bridge, new AgentLoop(options, new OpenAiChatClient(options, llm), bridge))
            .RunAsync(output);
        return (report, output.ToString());
    }
}
