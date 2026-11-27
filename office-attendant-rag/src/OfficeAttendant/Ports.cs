namespace OfficeAttendant;

/// <summary>A conversation turn. Role is "system", "user" or "assistant".</summary>
public sealed record ChatMessage(string Role, string Content);

/// <summary>A knowledge chunk. Its text starts with the title line, and that text is what gets embedded.</summary>
public sealed record Chunk(string Id, string Title, string Text);

/// <summary>A retrieved chunk with its similarity score to the query.</summary>
public sealed record Hit(string ChunkId, string Title, string Text, double Score);

/// <summary>Turns texts into vectors, one vector per input, in input order.</summary>
public interface IEmbedder
{
    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default);
}

/// <summary>Produces the assistant reply for a list of messages.</summary>
public interface IChatClient
{
    Task<string> CompleteAsync(IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken = default);
}

/// <summary>Holds the knowledge chunks as vectors for similarity search.</summary>
public interface IVectorStore
{
    string Collection { get; }

    /// <summary>Drops the collection if it exists and creates it empty with the given vector size.</summary>
    Task RecreateAsync(int dimension, CancellationToken cancellationToken = default);

    /// <summary>Stores the chunks with their vectors. Throws <see cref="ArgumentException"/> when the lengths differ.</summary>
    Task UpsertAsync(IReadOnlyList<Chunk> chunks, IReadOnlyList<float[]> vectors, CancellationToken cancellationToken = default);

    /// <summary>Returns at most <paramref name="topK"/> hits with a score of at least <paramref name="minScore"/>, best first.</summary>
    Task<IReadOnlyList<Hit>> SearchAsync(float[] vector, int topK, double minScore, CancellationToken cancellationToken = default);

    /// <summary>Returns the number of stored points, or 0 when the collection does not exist.</summary>
    Task<int> CountAsync(CancellationToken cancellationToken = default);
}

/// <summary>The chat backend failed: HTTP error, timeout, connection failure or unexpected reply.</summary>
public sealed class LlmException : Exception
{
    public LlmException(string message) : base(message)
    {
    }

    public LlmException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

/// <summary>The embeddings backend failed or returned an unexpected reply.</summary>
public sealed class EmbeddingException : Exception
{
    public EmbeddingException(string message) : base(message)
    {
    }

    public EmbeddingException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

/// <summary>The vector store failed to create, write or search the collection.</summary>
public sealed class VectorStoreException : Exception
{
    public VectorStoreException(string message) : base(message)
    {
    }

    public VectorStoreException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
