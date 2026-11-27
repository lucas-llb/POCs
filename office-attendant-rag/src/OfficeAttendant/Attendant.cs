namespace OfficeAttendant;

/// <summary>A knowledge section that backed an answer, with its best similarity score.</summary>
public sealed record Source(string Title, double Score);

/// <summary>The reply text and the sections it was based on. Sources are empty for the fallback answer.</summary>
public sealed record AnswerResult(string Answer, IReadOnlyList<Source> Sources);

/// <summary>
/// Answers a question: embeds it, retrieves the closest knowledge chunks and asks the chat model to reply from them.
/// Only the current message is embedded, so a follow-up that depends on earlier turns can miss its context.
/// </summary>
public sealed class Attendant
{
    private const string UserRole = "user";

    private readonly IEmbedder _embedder;
    private readonly IVectorStore _store;
    private readonly IChatClient _chat;

    public Attendant(IEmbedder embedder, IVectorStore store, IChatClient chat, int topK, double minScore, int historyMax)
    {
        ArgumentNullException.ThrowIfNull(embedder);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(chat);

        _embedder = embedder;
        _store = store;
        _chat = chat;
        TopK = topK;
        MinScore = minScore;
        HistoryMax = historyMax;
    }

    public int TopK { get; }

    public double MinScore { get; }

    /// <summary>The most recent history messages forwarded to the model. Zero or less forwards none.</summary>
    public int HistoryMax { get; }

    /// <summary>
    /// Returns the model's reply grounded in the retrieved chunks.
    /// With no relevant chunk the fallback answer is returned without calling the chat model,
    /// and a blank model reply also degrades to the fallback.
    /// </summary>
    public async Task<AnswerResult> AnswerAsync(string message, IReadOnlyList<ChatMessage>? history = null, CancellationToken cancellationToken = default)
    {
        var vectors = await _embedder.EmbedAsync([message], cancellationToken);
        var hits = await _store.SearchAsync(vectors[0], TopK, MinScore, cancellationToken);
        if (hits.Count == 0)
        {
            return Fallback();
        }

        List<ChatMessage> messages =
        [
            new("system", Prompts.SystemPrompt + Prompts.FormatContext(hits)),
            .. RecentHistory(history),
            new(UserRole, message),
        ];

        var reply = await _chat.CompleteAsync(messages, cancellationToken);
        if (string.IsNullOrWhiteSpace(reply))
        {
            return Fallback();
        }

        return new AnswerResult(reply.Trim(), UniqueSources(hits));
    }

    private static AnswerResult Fallback() => new(Prompts.FallbackAnswer, []);

    /// <summary>
    /// The last <see cref="HistoryMax"/> turns. The chat template expects the turns after the system prompt
    /// to start with the user, so a window that begins mid-exchange drops its leading assistant replies.
    /// </summary>
    private List<ChatMessage> RecentHistory(IReadOnlyList<ChatMessage>? history)
    {
        if (history is null || HistoryMax <= 0)
        {
            return [];
        }

        return history.TakeLast(HistoryMax).SkipWhile(turn => turn.Role != UserRole).ToList();
    }

    /// <summary>One source per title with its best score, highest first.</summary>
    private static List<Source> UniqueSources(IReadOnlyList<Hit> hits) =>
        hits.GroupBy(hit => hit.Title)
            .Select(group => new Source(group.Key, group.Max(hit => hit.Score)))
            .OrderByDescending(source => source.Score)
            .ToList();
}
