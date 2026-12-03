using System.Diagnostics;
using System.Text.Json;

namespace McpAgentDemo;

public sealed record ToolSelection(string Id, string Name, JsonElement Arguments);
public sealed class ToolAttempt(ToolSelection selection)
{
    public ToolSelection Selection { get; } = selection;
    public string Name => Selection.Name;
    public JsonElement Arguments => Selection.Arguments;
    public bool Dispatched { get; internal set; }
    public ToolReply? Result { get; internal set; }
}
public sealed record AgentResult(string Answer, string? Error, IReadOnlyList<ToolAttempt> Calls, double ElapsedMilliseconds);

public sealed class AgentLoop(AgentOptions options, OpenAiChatClient chat, McpToolBridge bridge)
{
    public async Task<AgentResult> RunAsync(string question, Func<ToolSelection, string?> policy,
        CancellationToken cancellationToken = default, Action<ToolAttempt>? onToolCompleted = null)
    {
        var calls = new List<ToolAttempt>();
        var watch = new Stopwatch();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        // Bound the entire scenario, not just each HTTP read.
        timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        try
        {
            var tools = await bridge.DiscoverAsync(timeout.Token);
            List<JsonElement> messages =
            [
                JsonSerializer.SerializeToElement(new { role = "system", content =
                    "Use native tools to obtain current facts. Do not guess facts or invent order IDs. " +
                    "Perform a requested write exactly once. Tool isError means failure, not a created order. " +
                    "Return only compact final JSON with the requested field names, without commentary." }),
                JsonSerializer.SerializeToElement(new { role = "user", content = question }),
            ];
            var ids = new HashSet<string>(StringComparer.Ordinal);
            watch.Start();
            for (var round = 0; ; round++)
            {
                var assistant = await chat.CompleteAsync(messages, tools, timeout.Token);
                if (!assistant.TryGetProperty("tool_calls", out var native) || native.ValueKind == JsonValueKind.Null)
                {
                    var answer = assistant.GetProperty("content").GetString();
                    if (string.IsNullOrWhiteSpace(answer)) throw new InvalidOperationException("LLM returned an empty final answer.");
                    return new AgentResult(answer, null, calls, watch.Elapsed.TotalMilliseconds);
                }
                var batch = new List<ToolAttempt>();
                // Validate the complete envelope before dispatching any member of a batch.
                foreach (var raw in native.EnumerateArray())
                {
                    var id = raw.GetProperty("id").GetString();
                    if (string.IsNullOrWhiteSpace(id) || !ids.Add(id))
                        throw new InvalidOperationException("Missing or duplicate native tool-call ID.");
                    if (raw.GetProperty("type").GetString() != "function")
                        throw new InvalidOperationException("Unsupported native tool-call type.");
                    var function = raw.GetProperty("function");
                    var name = function.GetProperty("name").GetString()!;
                    using var args = JsonDocument.Parse(function.GetProperty("arguments").GetString()!);
                    var attempt = new ToolAttempt(new ToolSelection(id, name, args.RootElement.Clone()));
                    calls.Add(attempt);
                    batch.Add(attempt);
                    var definition = tools.SingleOrDefault(t => t.Name == name)
                        ?? throw new InvalidOperationException("Unknown model-selected tool.");
                    ValidateArguments(definition.JsonSchema, attempt.Arguments);
                }
                if (round >= options.MaxToolRounds || calls.Count > options.MaxToolCalls)
                    throw new InvalidOperationException("Tool call/round budget exhausted.");
                messages.Add(assistant);
                foreach (var attempt in batch)
                {
                    var rejection = policy(attempt.Selection);
                    if (rejection is not null) throw new InvalidOperationException(rejection);
                    attempt.Dispatched = true;
                    attempt.Result = await bridge.CallAsync(attempt.Name, attempt.Arguments, timeout.Token);
                    onToolCompleted?.Invoke(attempt);
                    messages.Add(JsonSerializer.SerializeToElement(new { role = "tool",
                        tool_call_id = attempt.Selection.Id, content = attempt.Result.ToMessage() }));
                }
            }
        }
        catch (OperationCanceledException)
        {
            return new AgentResult("", cancellationToken.IsCancellationRequested ? "Cancelled." : "LLM/MCP timeout.",
                calls, watch.Elapsed.TotalMilliseconds);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Avoid logging HTTP bodies, token responses, or third-party exception text containing credentials.
            var reason = ex is InvalidOperationException ? ex.Message : $"Malformed response or transport failure ({ex.GetType().Name}).";
            return new AgentResult("", reason, calls, watch.Elapsed.TotalMilliseconds);
        }
    }

    private static void ValidateArguments(JsonElement schema, JsonElement arguments)
    {
        if (arguments.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Tool arguments must be a JSON object.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        var properties = schema.GetProperty("properties");
        foreach (var property in arguments.EnumerateObject())
        {
            if (!names.Add(property.Name) || !properties.TryGetProperty(property.Name, out var definition))
                throw new InvalidOperationException("Duplicate or unknown tool argument.");
            var valid = definition.GetProperty("type").GetString() switch
            {
                "string" => property.Value.ValueKind == JsonValueKind.String,
                "integer" => property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetInt32(out _),
                "number" => property.Value.ValueKind == JsonValueKind.Number,
                "boolean" => property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                _ => false,
            };
            if (!valid) throw new InvalidOperationException("Tool argument has the wrong JSON type.");
        }
        if (schema.TryGetProperty("required", out var required))
            foreach (var name in required.EnumerateArray())
                if (!names.Contains(name.GetString()!)) throw new InvalidOperationException("Required tool argument missing.");
    }
}
