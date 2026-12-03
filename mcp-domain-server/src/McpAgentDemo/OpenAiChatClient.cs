using System.Net.Http.Json;
using System.Text.Json;

namespace McpAgentDemo;

public sealed class OpenAiChatClient(AgentOptions options, HttpClient http)
{
    public async Task<JsonElement> CompleteAsync(IReadOnlyList<JsonElement> messages,
        IReadOnlyList<ToolDefinition> tools, CancellationToken cancellationToken)
    {
        var endpoint = new Uri(options.LlmBaseUrl.AbsoluteUri.TrimEnd('/') + "/chat/completions");
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(new
            {
                model = options.Model, messages, stream = false, temperature = 0, seed = 12345,
                tools = tools.Select(t => new { type = "function", function = new
                    { name = t.Name, description = t.Description, parameters = t.JsonSchema } }),
                tool_choice = "auto",
            }),
        };
        if (http.DefaultRequestHeaders.Authorization is not null)
            throw new InvalidOperationException("LLM client must not carry authorization.");
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"LLM HTTP {(int)response.StatusCode}.");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = json.RootElement;
        if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() != 1)
            throw new InvalidOperationException("Malformed LLM choices envelope.");
        var choice = choices[0];
        var reason = choice.GetProperty("finish_reason").GetString();
        if (reason is not ("stop" or "tool_calls"))
            throw new InvalidOperationException("LLM response truncated or unsupported finish reason.");
        var message = choice.GetProperty("message");
        if (message.GetProperty("role").GetString() != "assistant")
            throw new InvalidOperationException("LLM message must have assistant role.");
        var hasCalls = message.TryGetProperty("tool_calls", out var calls) && calls.ValueKind != JsonValueKind.Null;
        if ((reason == "tool_calls") != hasCalls ||
            (hasCalls && (calls.ValueKind != JsonValueKind.Array || calls.GetArrayLength() == 0)))
            throw new InvalidOperationException("Malformed native tool-call envelope.");
        if (hasCalls && message.TryGetProperty("content", out var content) && content.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
            throw new InvalidOperationException("Malformed assistant content.");
        return message.Clone();
    }
}
