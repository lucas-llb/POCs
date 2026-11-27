using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using OfficeAttendant.Tests.Support;

namespace OfficeAttendant.Tests;

/// <summary>Asks the real Gemma server one question. Skipped unless RUN_GEMMA_TESTS is "1".</summary>
public class GemmaLiveTests
{
    [GemmaFact]
    public async Task Hours_question_is_answered_from_the_hours_section()
    {
        var baseUrl = Environment.GetEnvironmentVariable("LLM_BASE_URL") ?? "http://127.0.0.1:8080/v1";
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(180) };
        var chat = new LlamaCppChatClient(http, baseUrl, "gemma", 0.2, 512, NullLogger<LlamaCppChatClient>.Instance);
        var embedder = new HashingEmbedder();
        var store = new InMemoryVectorStore("office");
        await Ingestion.IngestAsync(store, embedder, TestPaths.Knowledge);
        var attendant = new Attendant(embedder, store, chat, topK: 4, minScore: 0.2, historyMax: 6);

        var result = await attendant.AnswerAsync("What are your opening hours?");

        Assert.NotEmpty(result.Sources);
        Assert.Equal("Opening hours", result.Sources[0].Title);
        // "8am", "8 AM" and "6 p.m." all count: the model may restyle the times it was given.
        Assert.True(
            Regex.IsMatch(result.Answer, @"\b(8(:00)?\s?a|6(:00)?\s?p)\.?m", RegexOptions.IgnoreCase),
            $"The answer mentions neither 8am nor 6pm: {result.Answer}");
    }
}
