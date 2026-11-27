namespace OfficeAttendant;

/// <summary>
/// Vector store that keeps points in process memory and ranks them by cosine similarity.
/// Every instance owns its own collection, so two instances never share points.
/// </summary>
public sealed class InMemoryVectorStore : IVectorStore
{
    private readonly object _gate = new();
    private readonly List<StoredPoint> _points = [];
    private readonly Dictionary<string, int> _indexById = new(StringComparer.Ordinal);
    private int? _dimension;

    public InMemoryVectorStore(string collection)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collection);
        Collection = collection;
    }

    public string Collection { get; }

    public Task RecreateAsync(int dimension, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dimension);

        lock (_gate)
        {
            _points.Clear();
            _indexById.Clear();
            _dimension = dimension;
        }

        return Task.CompletedTask;
    }

    public Task UpsertAsync(IReadOnlyList<Chunk> chunks, IReadOnlyList<float[]> vectors, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (chunks.Count != vectors.Count)
        {
            throw new ArgumentException($"Got {chunks.Count} chunks but {vectors.Count} vectors.", nameof(vectors));
        }

        lock (_gate)
        {
            var dimension = RequireDimension();
            if (vectors.Any(vector => vector.Length != dimension))
            {
                throw new VectorStoreException($"Collection '{Collection}' holds vectors of size {dimension}.");
            }

            for (var i = 0; i < chunks.Count; i++)
            {
                var vector = (float[])vectors[i].Clone();
                var point = new StoredPoint(chunks[i], vector, Norm(vector));
                if (_indexById.TryGetValue(chunks[i].Id, out var existing))
                {
                    _points[existing] = point;
                }
                else
                {
                    _indexById[chunks[i].Id] = _points.Count;
                    _points.Add(point);
                }
            }
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Hit>> SearchAsync(float[] vector, int topK, double minScore, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            var dimension = RequireDimension();
            if (vector.Length != dimension)
            {
                throw new VectorStoreException($"Collection '{Collection}' holds vectors of size {dimension}, got a query of size {vector.Length}.");
            }

            if (topK <= 0)
            {
                return Task.FromResult<IReadOnlyList<Hit>>([]);
            }

            var queryNorm = Norm(vector);
            IReadOnlyList<Hit> hits = _points
                .Select(point => new Hit(point.Chunk.Id, point.Chunk.Title, point.Chunk.Text, Cosine(vector, queryNorm, point)))
                .Where(hit => hit.Score >= minScore)
                .OrderByDescending(hit => hit.Score)
                .Take(topK)
                .ToList();
            return Task.FromResult(hits);
        }
    }

    public Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            return Task.FromResult(_points.Count);
        }
    }

    private int RequireDimension() =>
        _dimension ?? throw new VectorStoreException($"Collection '{Collection}' does not exist.");

    private static double Norm(float[] vector)
    {
        double sum = 0;
        foreach (var value in vector)
        {
            sum += (double)value * value;
        }

        return Math.Sqrt(sum);
    }

    private static double Cosine(float[] query, double queryNorm, StoredPoint point)
    {
        if (queryNorm == 0 || point.Norm == 0)
        {
            return 0;
        }

        double dot = 0;
        for (var i = 0; i < query.Length; i++)
        {
            dot += (double)query[i] * point.Vector[i];
        }

        return dot / (queryNorm * point.Norm);
    }

    private sealed record StoredPoint(Chunk Chunk, float[] Vector, double Norm);
}
