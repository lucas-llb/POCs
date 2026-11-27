using OfficeAttendant.Tests.Support;
using Qdrant.Client;

namespace OfficeAttendant.Tests;

/// <summary>Runs the retrieval flow against a real Qdrant server at QDRANT_TEST_URL, in a throwaway collection.</summary>
public class QdrantServerTests : IAsyncLifetime
{
    private const double MinScore = 0.2;

    private readonly string _collection = $"test_{Guid.NewGuid():N}";
    private readonly HashingEmbedder _embedder = new();
    private QdrantClient? _client;
    private QdrantVectorStore? _store;

    public Task InitializeAsync()
    {
        _client = QdrantVectorStore.CreateClient(Environment.GetEnvironmentVariable("QDRANT_TEST_URL")!);
        _store = new QdrantVectorStore(_client, _collection);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_client is null)
        {
            return;
        }

        try
        {
            await _client.DeleteCollectionAsync(_collection);
        }
        finally
        {
            _client.Dispose();
        }
    }

    [QdrantServerFact]
    public async Task Ingested_knowledge_is_searchable_and_reingesting_does_not_duplicate()
    {
        var store = _store!;
        var expected = KnowledgeChunker.Load(TestPaths.Knowledge).Count;
        Assert.Equal(0, await store.CountAsync());

        await Ingestion.IngestAsync(store, _embedder, TestPaths.Knowledge);
        await Ingestion.IngestAsync(store, _embedder, TestPaths.Knowledge);

        Assert.Equal(expected, await store.CountAsync());
        Assert.Equal("Opening hours", (await SearchAsync("What are your opening hours?")).First().Title);
        Assert.Equal("Address and directions", (await SearchAsync("Where is the office?")).First().Title);
        Assert.Equal("Prices and payment methods", (await SearchAsync("How much does a consultation cost?")).First().Title);
        Assert.Empty(await SearchAsync("chocolate cake recipe"));
    }

    private async Task<IReadOnlyList<Hit>> SearchAsync(string question)
    {
        var vectors = await _embedder.EmbedAsync([question]);
        return await _store!.SearchAsync(vectors[0], topK: 4, MinScore);
    }
}
