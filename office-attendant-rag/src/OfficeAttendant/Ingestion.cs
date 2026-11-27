namespace OfficeAttendant;

/// <summary>Loads the knowledge file, embeds its chunks and rebuilds the vector collection from them.</summary>
public static class Ingestion
{
    private static readonly TimeSpan DefaultRetryDelay = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Recreates the collection from the knowledge file and returns the number of chunks stored.
    /// A file without chunks writes nothing and returns 0.
    /// </summary>
    public static async Task<int> IngestAsync(IVectorStore store, IEmbedder embedder, string path, CancellationToken cancellationToken = default)
    {
        var chunks = KnowledgeChunker.Load(path);
        if (chunks.Count == 0)
        {
            return 0;
        }

        var vectors = await embedder.EmbedAsync(chunks.Select(chunk => chunk.Text).ToList(), cancellationToken);
        await store.RecreateAsync(vectors[0].Length, cancellationToken);
        await store.UpsertAsync(chunks, vectors, cancellationToken);
        return chunks.Count;
    }

    /// <summary>
    /// Runs <see cref="IngestAsync"/> up to <paramref name="attempts"/> times while the backends are not ready yet.
    /// Only <see cref="EmbeddingException"/> and <see cref="VectorStoreException"/> are retried, and the last one is rethrown.
    /// A missing knowledge file fails at once.
    /// </summary>
    public static async Task<int> IngestWithRetriesAsync(
        IVectorStore store,
        IEmbedder embedder,
        string path,
        int attempts = 30,
        TimeSpan? delay = null,
        Func<TimeSpan, CancellationToken, Task>? wait = null,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);
        var pause = delay ?? DefaultRetryDelay;
        wait ??= Task.Delay;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await IngestAsync(store, embedder, path, cancellationToken);
            }
            catch (Exception exception) when (exception is EmbeddingException or VectorStoreException && attempt < attempts)
            {
                logger?.LogWarning(exception, "Ingestion attempt {Attempt} of {Attempts} failed, retrying in {Delay}.", attempt, attempts, pause);
                await wait(pause, cancellationToken);
            }
        }
    }
}
