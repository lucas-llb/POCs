using Grpc.Core;
using Qdrant.Client;
using Qdrant.Client.Grpc;

namespace OfficeAttendant;

/// <summary>
/// Vector store backed by a Qdrant collection over gRPC, using cosine distance.
/// Point ids are the chunk positions, which stay stable because ingestion always recreates the collection.
/// The store does not own the client, so the caller disposes it.
/// </summary>
public sealed class QdrantVectorStore : IVectorStore
{
    private const int UpsertBatchSize = 100;
    private const int DefaultGrpcPort = 6334;

    private readonly QdrantClient _client;

    public QdrantVectorStore(QdrantClient client, string collection)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(collection);
        _client = client;
        Collection = collection;
    }

    public string Collection { get; }

    /// <summary>Builds a gRPC client from a URL such as <c>http://qdrant:6334</c>. A URL without a port uses 6334.</summary>
    public static QdrantClient CreateClient(string url)
    {
        var uri = new Uri(url, UriKind.Absolute);
        var port = uri.IsDefaultPort ? DefaultGrpcPort : uri.Port;
        return new QdrantClient(uri.Host, port, https: uri.Scheme == Uri.UriSchemeHttps);
    }

    public Task RecreateAsync(int dimension, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dimension);
        return GuardAsync("recreate", async () =>
        {
            if (await _client.CollectionExistsAsync(Collection, cancellationToken))
            {
                await _client.DeleteCollectionAsync(Collection, cancellationToken: cancellationToken);
            }

            var parameters = new VectorParams { Size = (ulong)dimension, Distance = Distance.Cosine };
            await _client.CreateCollectionAsync(Collection, parameters, cancellationToken: cancellationToken);
        }, cancellationToken);
    }

    public Task UpsertAsync(IReadOnlyList<Chunk> chunks, IReadOnlyList<float[]> vectors, CancellationToken cancellationToken = default)
    {
        if (chunks.Count != vectors.Count)
        {
            throw new ArgumentException($"Got {chunks.Count} chunks but {vectors.Count} vectors.", nameof(vectors));
        }

        return GuardAsync("upsert", async () =>
        {
            var points = new List<PointStruct>(chunks.Count);
            for (var i = 0; i < chunks.Count; i++)
            {
                points.Add(new PointStruct
                {
                    Id = (ulong)i,
                    Vectors = vectors[i],
                    Payload =
                    {
                        ["chunk_id"] = chunks[i].Id,
                        ["title"] = chunks[i].Title,
                        ["text"] = chunks[i].Text,
                    },
                });
            }

            foreach (var batch in points.Chunk(UpsertBatchSize))
            {
                await _client.UpsertAsync(Collection, batch, wait: true, cancellationToken: cancellationToken);
            }
        }, cancellationToken);
    }

    public Task<IReadOnlyList<Hit>> SearchAsync(float[] vector, int topK, double minScore, CancellationToken cancellationToken = default)
    {
        return GuardAsync<IReadOnlyList<Hit>>("search", async () =>
        {
            if (topK <= 0)
            {
                return [];
            }

            var points = await _client.QueryAsync(
                Collection,
                query: vector,
                limit: (ulong)topK,
                scoreThreshold: (float)minScore,
                payloadSelector: true,
                cancellationToken: cancellationToken);
            return points.Select(ToHit).ToList();
        }, cancellationToken);
    }

    public Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        return GuardAsync("count", async () =>
        {
            if (!await _client.CollectionExistsAsync(Collection, cancellationToken))
            {
                return 0;
            }

            var count = await _client.CountAsync(Collection, exact: true, cancellationToken: cancellationToken);
            return checked((int)count);
        }, cancellationToken);
    }

    private static Hit ToHit(ScoredPoint point) => new(
        PayloadText(point, "chunk_id"),
        PayloadText(point, "title"),
        PayloadText(point, "text"),
        point.Score);

    private static string PayloadText(ScoredPoint point, string key) =>
        point.Payload.TryGetValue(key, out var value) ? value.StringValue : string.Empty;

    private async Task GuardAsync(string operation, Func<Task> action, CancellationToken cancellationToken)
    {
        await GuardAsync(operation, async () =>
        {
            await action();
            return 0;
        }, cancellationToken);
    }

    private async Task<T> GuardAsync<T>(string operation, Func<Task<T>> action, CancellationToken cancellationToken)
    {
        try
        {
            return await action();
        }
        catch (RpcException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception exception) when (exception is RpcException or QdrantException or HttpRequestException)
        {
            throw new VectorStoreException($"Qdrant {operation} on collection '{Collection}' failed: {exception.Message}", exception);
        }
    }
}
