using OfficeAttendant.Tests.Support;

namespace OfficeAttendant.Tests;

public class IngestionTests
{
    [Fact]
    public async Task Ingestion_is_retried_with_the_given_delay_until_the_embedder_recovers()
    {
        var embedder = new FlakyEmbedder(failures: 3);
        var store = new InMemoryVectorStore("office");
        var waits = new List<TimeSpan>();
        var expected = KnowledgeChunker.Load(TestPaths.Knowledge).Count;

        var count = await Ingestion.IngestWithRetriesAsync(
            store,
            embedder,
            TestPaths.Knowledge,
            attempts: 5,
            delay: TimeSpan.FromSeconds(2),
            wait: (delay, _) =>
            {
                waits.Add(delay);
                return Task.CompletedTask;
            });

        Assert.Equal(expected, count);
        Assert.Equal(4, embedder.Calls);
        Assert.Equal(Enumerable.Repeat(TimeSpan.FromSeconds(2), 3), waits);
        Assert.Equal(expected, await store.CountAsync());
    }

    private sealed class FlakyEmbedder(int failures) : IEmbedder
    {
        private readonly HashingEmbedder _inner = new();
        private int _remainingFailures = failures;

        public int Calls { get; private set; }

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
        {
            Calls++;
            if (_remainingFailures > 0)
            {
                _remainingFailures--;
                throw new EmbeddingException("The embeddings backend is not ready.");
            }

            return _inner.EmbedAsync(texts, cancellationToken);
        }
    }
}
