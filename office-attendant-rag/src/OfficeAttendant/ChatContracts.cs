namespace OfficeAttendant;

/// <summary>Body of <c>POST /api/chat</c>. History holds earlier turns, oldest first.</summary>
public sealed record ChatRequest(string? Message, List<HistoryItem>? History);

/// <summary>One earlier turn. Role is "user" or "assistant".</summary>
public sealed record HistoryItem(string? Role, string? Content);

/// <summary>A knowledge section reported with an answer.</summary>
public sealed record SourceDto(string Title, double Score);

/// <summary>Reply of <c>POST /api/chat</c>.</summary>
public sealed record ChatResponse(string Answer, IReadOnlyList<SourceDto> Sources);

/// <summary>Body returned with status 503 when a backend (chat model, embeddings or vector store) fails.</summary>
public sealed record UnavailableResponse(string Detail)
{
    public const string DefaultDetail = "Service temporarily unavailable. Please try again shortly.";

    public static UnavailableResponse Default { get; } = new(DefaultDetail);
}

/// <summary>Checks a <see cref="ChatRequest"/> and reports every problem keyed by the offending field.</summary>
public static class ChatRequestValidator
{
    public const int MaxMessageChars = 2000;
    public const int MaxHistoryItems = 50;
    public const int MaxHistoryContentChars = 4000;

    /// <summary>Returns the errors by field name, empty when the request is valid. The message is judged after trimming.</summary>
    public static Dictionary<string, string[]> Validate(ChatRequest? request)
    {
        var errors = new Dictionary<string, string[]>();
        var message = request?.Message?.Trim();
        if (string.IsNullOrEmpty(message))
        {
            errors["message"] = ["The message is required."];
        }
        else if (message.Length > MaxMessageChars)
        {
            errors["message"] = [$"The message must have at most {MaxMessageChars} characters."];
        }

        var history = request?.History;
        if (history is null)
        {
            return errors;
        }

        if (history.Count > MaxHistoryItems)
        {
            errors["history"] = [$"The history must have at most {MaxHistoryItems} items."];
        }

        for (var i = 0; i < history.Count; i++)
        {
            var item = history[i];
            if (item is null)
            {
                errors[$"history[{i}]"] = ["The history item is required."];
                continue;
            }

            if (item.Role is not ("user" or "assistant"))
            {
                errors[$"history[{i}].role"] = ["The role must be 'user' or 'assistant'."];
            }

            if (item.Content is null)
            {
                errors[$"history[{i}].content"] = ["The content is required."];
            }
            else if (item.Content.Length > MaxHistoryContentChars)
            {
                errors[$"history[{i}].content"] = [$"The content must have at most {MaxHistoryContentChars} characters."];
            }
        }

        return errors;
    }
}
