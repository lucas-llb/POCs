using OfficeAttendant.Tests.Support;

namespace OfficeAttendant.Tests;

public class AttendantTests
{
    private const string HoursQuestion = "What are your opening hours?";

    private readonly FakeChatClient _chat = new();

    [Fact]
    public async Task Question_with_hits_asks_the_chat_once_with_the_context_and_reports_the_sources()
    {
        var attendant = await CreateAttendantAsync();

        var result = await attendant.AnswerAsync(HoursQuestion);

        var messages = Assert.Single(_chat.Calls);
        Assert.Equal(["system", "user"], messages.Select(m => m.Role));
        Assert.Contains(Prompts.SystemPrompt, messages[0].Content);
        Assert.Contains("8am to 6pm", messages[0].Content);
        Assert.Equal(HoursQuestion, messages[^1].Content);

        Assert.Equal("Simulated answer (fake mode).", result.Answer);
        Assert.Equal("Opening hours", result.Sources[0].Title);
        Assert.Equal(result.Sources.Select(s => s.Title).Distinct(), result.Sources.Select(s => s.Title));
        Assert.Equal(result.Sources.OrderByDescending(s => s.Score), result.Sources);
    }

    [Fact]
    public async Task Off_topic_question_returns_the_fallback_without_calling_the_chat()
    {
        var attendant = await CreateAttendantAsync();

        var result = await attendant.AnswerAsync("chocolate cake recipe");

        Assert.Equal(Prompts.FallbackAnswer, result.Answer);
        Assert.Empty(result.Sources);
        Assert.Empty(_chat.Calls);
    }

    [Fact]
    public async Task Blank_reply_returns_the_fallback_without_sources()
    {
        var chat = new FakeChatClient("   ");
        var attendant = await CreateAttendantAsync(chat);

        var result = await attendant.AnswerAsync(HoursQuestion);

        Assert.Equal(Prompts.FallbackAnswer, result.Answer);
        Assert.Empty(result.Sources);
        Assert.Single(chat.Calls);
    }

    [Theory]
    [InlineData(4, 8, "m4,m5,m6,m7")]
    [InlineData(3, 6, "m4,m5")]
    public async Task History_is_trimmed_to_the_last_turns_and_starts_with_the_user(int historyMax, int turns, string expected)
    {
        var attendant = await CreateAttendantAsync(historyMax: historyMax);
        var history = Enumerable.Range(0, turns)
            .Select(i => new ChatMessage(i % 2 == 0 ? "user" : "assistant", $"m{i}"))
            .ToList();

        await attendant.AnswerAsync(HoursQuestion, history);

        var messages = Assert.Single(_chat.Calls);
        var forwarded = messages.Skip(1).SkipLast(1).ToList();
        Assert.Equal(expected.Split(','), forwarded.Select(m => m.Content));
        Assert.Equal("user", forwarded[0].Role);
        Assert.Equal(HoursQuestion, messages[^1].Content);
        Assert.Equal(turns, history.Count);
    }

    private async Task<Attendant> CreateAttendantAsync(FakeChatClient? chat = null, int historyMax = 6)
    {
        var embedder = new HashingEmbedder();
        var store = new InMemoryVectorStore("office");
        await Ingestion.IngestAsync(store, embedder, TestPaths.Knowledge);
        return new Attendant(embedder, store, chat ?? _chat, topK: 4, minScore: 0.2, historyMax);
    }
}
