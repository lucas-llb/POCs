using OfficeAttendant.Tests.Support;

namespace OfficeAttendant.Tests;

public class RetrievalTests
{
    private const double MinScore = 0.2;

    private readonly HashingEmbedder _embedder = new();
    private readonly InMemoryVectorStore _store = new("office");

    [Fact]
    public async Task Ingest_stores_every_chunk_once_even_when_repeated()
    {
        var expected = KnowledgeChunker.Load(TestPaths.Knowledge).Count;

        var first = await Ingestion.IngestAsync(_store, _embedder, TestPaths.Knowledge);
        var second = await Ingestion.IngestAsync(_store, _embedder, TestPaths.Knowledge);

        Assert.Equal(expected, first);
        Assert.Equal(expected, second);
        Assert.Equal(expected, await _store.CountAsync());
    }

    [Theory]
    [InlineData("What are your opening hours?", "Opening hours")]
    [InlineData("Where is the office?", "Address and directions")]
    [InlineData("How much does a consultation cost?", "Prices and payment methods")]
    public async Task Question_finds_its_section_first(string question, string expectedTitle)
    {
        await Ingestion.IngestAsync(_store, _embedder, TestPaths.Knowledge);

        var hits = await SearchAsync(question);

        Assert.NotEmpty(hits);
        Assert.Equal(expectedTitle, hits[0].Title);
    }

    [Fact]
    public async Task Off_topic_question_finds_nothing()
    {
        await Ingestion.IngestAsync(_store, _embedder, TestPaths.Knowledge);

        var hits = await SearchAsync("chocolate cake recipe");

        Assert.Empty(hits);
    }

    private async Task<IReadOnlyList<Hit>> SearchAsync(string question)
    {
        var vectors = await _embedder.EmbedAsync([question]);
        return await _store.SearchAsync(vectors[0], topK: 4, MinScore);
    }
}
