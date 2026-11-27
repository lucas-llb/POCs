using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OfficeAttendant;

/// <summary>
/// Chat client for the llama.cpp server's OpenAI-compatible <c>/chat/completions</c> endpoint.
/// The request timeout belongs to the <see cref="HttpClient"/> handed in by the caller.
/// </summary>
public sealed class LlamaCppChatClient : IChatClient
{
    private const string ThoughtChannelMarker = "<|channel>";
    private const int LoggedBodyChars = 500;

    private readonly HttpClient _http;
    private readonly string _endpoint;
    private readonly string _model;
    private readonly double _temperature;
    private readonly int _maxTokens;
    private readonly ILogger<LlamaCppChatClient> _logger;

    public LlamaCppChatClient(
        HttpClient http,
        string baseUrl,
        string model,
        double temperature,
        int maxTokens,
        ILogger<LlamaCppChatClient> logger)
    {
        _http = http;
        _endpoint = $"{baseUrl.TrimEnd('/')}/chat/completions";
        _model = model;
        _temperature = temperature;
        _maxTokens = maxTokens;
        _logger = logger;
    }

    public async Task<string> CompleteAsync(IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken = default)
    {
        var payload = new ChatRequestBody(
            _model,
            messages.Select(m => new ChatMessageBody(m.Role, m.Content)).ToList(),
            _temperature,
            _maxTokens);

        using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "llama.cpp chat returned HTTP {StatusCode}. Body: {Body}",
                    (int)response.StatusCode,
                    body.Length > LoggedBodyChars ? body[..LoggedBodyChars] : body);
                throw new LlmException($"llama.cpp chat returned HTTP {(int)response.StatusCode}");
            }

            return ReadReply(body);
        }
        catch (HttpRequestException ex)
        {
            throw new LlmException("llama.cpp chat request failed.", ex);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new LlmException("llama.cpp chat request timed out.", ex);
        }
        catch (JsonException ex)
        {
            throw new LlmException("llama.cpp chat returned invalid JSON.", ex);
        }
    }

    private string ReadReply(string body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("choices", out var choices)
            || choices.ValueKind != JsonValueKind.Array
            || choices.GetArrayLength() == 0)
        {
            throw new LlmException("llama.cpp chat returned an unexpected response shape.");
        }

        var choice = choices[0];
        if (choice.ValueKind != JsonValueKind.Object
            || !choice.TryGetProperty("message", out var message)
            || message.ValueKind != JsonValueKind.Object)
        {
            throw new LlmException("llama.cpp chat returned an unexpected response shape.");
        }

        var content = ReadOptionalString(message, "content");
        var reasoning = ReadOptionalString(message, "reasoning_content");
        var finishReason = choice.TryGetProperty("finish_reason", out var finish) && finish.ValueKind == JsonValueKind.String
            ? finish.GetString()
            : null;

        if (string.Equals(finishReason, "length", StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "llama.cpp chat stopped with finish_reason=length: the reply hit max_tokens {MaxTokens} or the server context size.",
                _maxTokens);
        }

        if (content.Contains(ThoughtChannelMarker, StringComparison.Ordinal))
        {
            _logger.LogWarning("llama.cpp chat reply contains the {Marker} thought channel marker, so it is discarded.", ThoughtChannelMarker);
            return string.Empty;
        }

        var reply = content.Trim();
        if (reply.Length == 0 && reasoning.Trim().Length > 0)
        {
            _logger.LogWarning("llama.cpp chat returned empty content but non-empty reasoning_content ({ReasoningChars} chars).", reasoning.Length);
        }

        return reply;
    }

    private static string ReadOptionalString(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return string.Empty;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new LlmException("llama.cpp chat returned an unexpected response shape.");
        }

        return value.GetString() ?? string.Empty;
    }

    private sealed record ChatRequestBody(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] IReadOnlyList<ChatMessageBody> Messages,
        [property: JsonPropertyName("temperature")] double Temperature,
        [property: JsonPropertyName("max_tokens")] int MaxTokens);

    private sealed record ChatMessageBody(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] string Content);
}
