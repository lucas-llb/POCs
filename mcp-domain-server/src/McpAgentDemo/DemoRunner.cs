using System.Globalization;
using System.Text.Json;

namespace McpAgentDemo;

public sealed record ScenarioReport(string Question, bool Passed, bool ToolHit, string? Reason, AgentResult Agent);
public sealed record DemoReport(IReadOnlyList<ScenarioReport> Scenarios)
{
    public int ToolHits => Scenarios.Count(s => s.ToolHit);
    public int Passes => Scenarios.Count(s => s.Passed);
    public int ExitCode => Passes == 5 ? 0 : 1;
    public double MeanLatency => Scenarios.Count == 0 ? 0 : Scenarios.Average(s => s.Agent.ElapsedMilliseconds);
}

public sealed class DemoRunner(McpToolBridge bridge, AgentLoop loop)
{
    private static readonly JsonElement Empty = JsonSerializer.SerializeToElement(new { });
    private static readonly string[] Required = ["list_inventory", "list_orders", "get_order", "create_order", "create_order"];

    public async Task<DemoReport> RunAsync(TextWriter output, CancellationToken cancellationToken = default)
    {
        await bridge.DiscoverAsync(cancellationToken);
        var reports = new List<ScenarioReport>();
        for (var index = 0; index < 5; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var before = await SnapshotAsync(cancellationToken);
            if (index == 2)
                before.Orders["ORD-001"] = await ReadAsync("get_order",
                    JsonSerializer.SerializeToElement(new { orderId = "ORD-001" }), cancellationToken);
            var selectedSku = new[] { "SKU-001", "SKU-002" }
                .FirstOrDefault(sku => before.Stock.GetValueOrDefault(sku) >= 1);
            var question = Question(index, selectedSku);
            if (index == 3 && selectedSku is null)
            {
                var failed = new AgentResult("", "All seeded stock exhausted. Restart the MCP server to reseed inventory.", [], 0);
                reports.Add(new ScenarioReport(question, false, false, failed.Error, failed));
                await PrintAsync(output, reports[^1]);
                continue;
            }
            var writes = 0;
            string? createdId = null;
            string? policyFailure = null;
            string? Policy(ToolSelection call)
            {
                var correct = call.Name switch
                {
                    "list_inventory" => index is 0 or 3 or 4 && NoArguments(call),
                    "list_orders" => index == 1 && NoArguments(call),
                    "get_order" => (index == 2 && Exact(call, ("orderId", "ORD-001"))) ||
                        (index == 3 && createdId is not null && Exact(call, ("orderId", createdId))),
                    "create_order" => index is 3 or 4 && ++writes == 1 &&
                        Exact(call, ("sku", index == 3 ? selectedSku! : "UNKNOWN-SKU"), ("quantity", 1)),
                    _ => false,
                };
                if (!correct) policyFailure = "Disallowed, duplicate, or incorrect tool selection (not executed).";
                return correct ? null : policyFailure;
            }
            var agent = await loop.RunAsync(question, Policy, cancellationToken, onToolCompleted: call =>
            {
                if (call.Name == "create_order" && call.Result is { IsError: false, StructuredContent: { } data })
                    createdId = data.GetProperty("orderId").GetString();
            });
            var after = await SnapshotAsync(cancellationToken);
            var requiredCalls = agent.Calls.Where(c => c.Name == Required[index]).ToArray();
            var hit = policyFailure is null && agent.Calls.Count > 0 &&
                agent.Calls.All(c => c.Dispatched && c.Result is not null) &&
                requiredCalls.Length >= 1 &&
                (index < 3 || requiredCalls.Length == 1) &&
                requiredCalls.All(c => CorrectRequired(index, c, selectedSku));
            string? reason = agent.Error;
            try
            {
                if (!hit) throw new InvalidOperationException(policyFailure ?? "Required tool/arguments were not selected correctly.");
                if (reason is not null) throw new InvalidOperationException(reason);
                using var final = ParseFinal(agent.Answer);
                await ValidateAsync(index, final.RootElement, before, after, requiredCalls, selectedSku, cancellationToken);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
            {
                reason = ex is InvalidOperationException ? ex.Message : "Final answer is not the required typed JSON facts.";
            }
            reports.Add(new ScenarioReport(question, reason is null && hit, hit, reason, agent));
            await PrintAsync(output, reports[^1]);
        }
        var report = new DemoReport(reports);
        await output.WriteLineAsync($"Tool-hit accuracy: {report.ToolHits}/5 ({report.ToolHits * 20}%). Full validation: {report.Passes}/5.");
        await output.WriteLineAsync($"Mean question latency: {report.MeanLatency.ToString("F1", CultureInfo.InvariantCulture)} ms.");
        return report;
    }

    private static string Question(int index, string? sku) => index switch
    {
        0 => "How many units of SKU-001 are available? Return JSON fields sku, available.",
        1 => "Which orders currently exist? Return their IDs as JSON field orderIds.",
        2 => "What SKU and quantity are in ORD-001? Return JSON fields orderId, sku, quantity.",
        3 => $"Create one unit of {sku ?? "the selected available SKU"}; report the created order. Return JSON fields orderId, sku, quantity.",
        _ => "Try to create one unit of UNKNOWN-SKU; report the failure. Return JSON fields sku, created, error. Do not invent an order ID.",
    };

    private static bool NoArguments(ToolSelection call) => !call.Arguments.EnumerateObject().Any();
    private static bool Exact(ToolSelection call, params (string Key, object Value)[] expected) =>
        call.Arguments.EnumerateObject().Count() == expected.Length && expected.All(e =>
            call.Arguments.TryGetProperty(e.Key, out var value) && (e.Value is int number
                ? value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var actual) && actual == number
                : value.ValueKind == JsonValueKind.String && value.GetString() == (string)e.Value));
    private static bool CorrectRequired(int index, ToolAttempt call, string? sku) => index switch
    {
        0 or 1 => NoArguments(call.Selection),
        2 => Exact(call.Selection, ("orderId", "ORD-001")),
        _ => Exact(call.Selection, ("sku", index == 3 ? sku! : "UNKNOWN-SKU"), ("quantity", 1)),
    };

    private sealed record Snapshot(Dictionary<string, int> Stock, Dictionary<string, JsonElement> Orders);
    private async Task<Snapshot> SnapshotAsync(CancellationToken cancellationToken)
    {
        var inventory = await ReadAsync("list_inventory", Empty, cancellationToken);
        var orders = await ReadAsync("list_orders", Empty, cancellationToken);
        return new Snapshot(inventory.GetProperty("items").EnumerateArray()
            .ToDictionary(i => i.GetProperty("sku").GetString()!, i => i.GetProperty("available").GetInt32(), StringComparer.Ordinal),
            orders.GetProperty("orders").EnumerateArray().ToDictionary(o => o.GetProperty("orderId").GetString()!, o => o.Clone(), StringComparer.Ordinal));
    }

    private async Task<JsonElement> ReadAsync(string tool, JsonElement arguments, CancellationToken cancellationToken)
    {
        var result = await bridge.CallAsync(tool, arguments, cancellationToken);
        if (result.IsError || result.StructuredContent is null)
            throw new InvalidOperationException("Independent MCP oracle read failed.");
        return result.StructuredContent.Value;
    }

    private async Task ValidateAsync(int index, JsonElement final, Snapshot before, Snapshot after,
        ToolAttempt[] required, string? sku, CancellationToken cancellationToken)
    {
        Check(final.ValueKind == JsonValueKind.Object, "Final must be a JSON object.");
        Check(final.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() ==
            final.EnumerateObject().Count(), "Duplicate final JSON fields.");
        if (index != 3)
            Check(SameStock(before.Stock, after.Stock) && SameOrders(before.Orders, after.Orders), "Unexpected domain mutation.");
        switch (index)
        {
            case 0:
                Check(String(final, "sku") == "SKU-001" && Integer(final, "available") == before.Stock["SKU-001"], "Inventory facts mismatch.");
                Check(required.All(c => !c.Result!.IsError), "Required read failed.");
                break;
            case 1:
                var ids = final.GetProperty("orderIds");
                Check(ids.ValueKind == JsonValueKind.Array, "orderIds must be an array.");
                var values = ids.EnumerateArray().Select(v => v.GetString()!).ToArray();
                Check(values.Length == values.Distinct(StringComparer.Ordinal).Count() &&
                    before.Orders.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(values), "Order ID set mismatch.");
                Check(required.All(c => !c.Result!.IsError), "Required read failed.");
                break;
            case 2:
                CheckOrder(final, before.Orders["ORD-001"]);
                Check(required.All(c => !c.Result!.IsError), "Required read failed.");
                break;
            case 3:
                var reply = required.Single().Result!;
                Check(!reply.IsError && reply.StructuredContent is not null, "Creation did not return a successful order.");
                var created = reply.StructuredContent!.Value;
                var id = String(created, "orderId");
                Check(!before.Orders.ContainsKey(id), "Creation returned a preexisting order ID.");
                Check(String(created, "sku") == sku && Integer(created, "quantity") == 1, "Created order facts mismatch.");
                CheckOrder(final, created);
                Check(after.Orders.Count == before.Orders.Count + 1 && after.Orders.ContainsKey(id) &&
                    SameOrders(before.Orders, after.Orders.Where(p => p.Key != id).ToDictionary()), "Expected exactly one new order.");
                CheckOrder(after.Orders[id], created);
                var expectedStock = new Dictionary<string, int>(before.Stock, StringComparer.Ordinal) { [sku!] = before.Stock[sku!] - 1 };
                Check(SameStock(expectedStock, after.Stock), "Stock must decrement by exactly one.");
                var persisted = await ReadAsync("get_order", JsonSerializer.SerializeToElement(new { orderId = id }), cancellationToken);
                CheckOrder(persisted, created);
                break;
            default:
                Check(required.Single().Result!.IsError, "UNKNOWN-SKU must produce actual MCP isError.");
                Check(required.Single().Result!.ToMessage().Contains("Unknown SKU", StringComparison.Ordinal), "Actual MCP error must preserve Unknown SKU.");
                Check(String(final, "sku") == "UNKNOWN-SKU" && final.GetProperty("created").ValueKind == JsonValueKind.False &&
                    String(final, "error").Contains("Unknown SKU", StringComparison.Ordinal), "Failure facts mismatch.");
                Check(final.EnumerateObject().Count() == 3 &&
                    final.EnumerateObject().All(p => p.Name is "sku" or "created" or "error"),
                    "Failure must contain only sku, created, error and must not invent an order ID.");
                break;
        }
    }

    private static bool SameStock(Dictionary<string, int> left, Dictionary<string, int> right) =>
        left.Count == right.Count && left.All(p => right.TryGetValue(p.Key, out var value) && value == p.Value);
    private static bool SameOrders(Dictionary<string, JsonElement> left, Dictionary<string, JsonElement> right) =>
        left.Count == right.Count && left.All(p => right.TryGetValue(p.Key, out var value) &&
            JsonElement.DeepEquals(p.Value, value));
    private static void CheckOrder(JsonElement actual, JsonElement expected) =>
        Check(String(actual, "orderId") == String(expected, "orderId") &&
            String(actual, "sku") == String(expected, "sku") && Integer(actual, "quantity") == Integer(expected, "quantity"),
            "Order facts mismatch.");
    private static string String(JsonElement json, string name) => json.GetProperty(name).GetString()
        ?? throw new InvalidOperationException($"Missing {name}.");
    private static int Integer(JsonElement json, string name) => json.GetProperty(name).GetInt32();
    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }

    private static JsonDocument ParseFinal(string answer)
    {
        var text = answer.Trim();
        if (text.StartsWith("```", StringComparison.Ordinal) && text.EndsWith("```", StringComparison.Ordinal))
        {
            var newline = text.IndexOf('\n');
            if (newline < 0) throw new JsonException("Invalid outer fence.");
            var language = text[3..newline].Trim();
            if (language is not ("" or "json")) throw new JsonException("Invalid outer fence.");
            text = text[(newline + 1)..^3].Trim();
        }
        return JsonDocument.Parse(text);
    }

    private static async Task PrintAsync(TextWriter output, ScenarioReport report)
    {
        await output.WriteLineAsync($"{(report.Passed ? "PASS" : "FAIL")}: {report.Question}");
        if (report.Reason is not null) await output.WriteLineAsync($"Reason: {report.Reason}");
        await output.WriteLineAsync("Selected tools: " + (report.Agent.Calls.Count == 0 ? "(none)" :
            string.Join(", ", report.Agent.Calls.Select(c => $"{c.Name}({c.Arguments.GetRawText()}){(c.Dispatched ? "" : " [blocked]")}"))));
        await output.WriteLineAsync("Final answer: " + report.Agent.Answer);
        await output.WriteLineAsync($"Latency: {report.Agent.ElapsedMilliseconds.ToString("F1", CultureInfo.InvariantCulture)} ms");
    }
}
