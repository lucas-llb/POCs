using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OfficeAttendant;

/// <summary>
/// Embeddings client for the llama.cpp server's OpenAI-compatible <c>/embeddings</c> endpoint.
/// Inputs are sent in batches, and the vectors come back in input order.
/// The request timeout belongs to the <see cref="HttpClient"/> handed in by the caller.
/// </summary>
public sealed class LlamaCppEmbedder : IEmbedder
{
    private const int LoggedBodyChars = 500;

    private readonly HttpClient _http;
    private readonly string _endpoint;
    private readonly string _model;
    private readonly ILogger<LlamaCppEmbedder> _logger;
    private readonly int _batchSize;

    public LlamaCppEmbedder(
        HttpClient http,
        string baseUrl,
        string model,
        ILogger<LlamaCppEmbedder> logger,
        int batchSize = 16)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        _http = http;
        _endpoint = $"{baseUrl.TrimEnd('/')}/embeddings";
        _model = model;
        _logger = logger;
        _batchSize = batchSize;
    }

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
    {
        var vectors = new List<float[]>(texts.Count);
        foreach (var batch in texts.Chunk(_batchSize))
        {
            vectors.AddRange(await EmbedBatchAsync(batch, cancellationToken));
        }

        return vectors;
    }

    private async Task<IReadOnlyList<float[]>> EmbedBatchAsync(string[] batch, CancellationToken cancellationToken)
    {
        var payload = new EmbeddingRequestBody(_model, batch);
        using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "llama.cpp embeddings returned HTTP {StatusCode}. Body: {Body}",
                    (int)response.StatusCode,
                    body.Length > LoggedBodyChars ? body[..LoggedBodyChars] : body);
                throw new EmbeddingException($"llama.cpp embeddings returned HTTP {(int)response.StatusCode}");
            }

            return ReadVectors(body, batch.Length);
        }
        catch (HttpRequestException ex)
        {
            throw new EmbeddingException("llama.cpp embeddings request failed.", ex);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new EmbeddingException("llama.cpp embeddings request timed out.", ex);
        }
        catch (JsonException ex)
        {
            throw new EmbeddingException("llama.cpp embeddings returned invalid JSON.", ex);
        }
    }

    private static IReadOnlyList<float[]> ReadVectors(string body, int expectedCount)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Array)
        {
            throw new EmbeddingException("llama.cpp embeddings returned an unexpected response shape.");
        }

        if (data.GetArrayLength() != expectedCount)
        {
            throw new EmbeddingException(
                $"llama.cpp embeddings returned {data.GetArrayLength()} vectors for {expectedCount} inputs.");
        }

        var items = new List<(int Index, float[] Vector)>(expectedCount);
        foreach (var item in data.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("embedding", out var embedding))
            {
                throw new EmbeddingException("llama.cpp embeddings returned an unexpected response shape.");
            }

            var index = item.TryGetProperty("index", out var indexElement) && indexElement.TryGetInt32(out var parsedIndex)
                ? parsedIndex
                : items.Count;
            items.Add((index, ReadVector(embedding)));
        }

        items.Sort(static (left, right) => left.Index.CompareTo(right.Index));
        for (var position = 0; position < items.Count; position++)
        {
            if (items[position].Index != position)
            {
                throw new EmbeddingException("llama.cpp embeddings returned unexpected vector indexes.");
            }
        }

        return items.Select(item => item.Vector).ToList();
    }

    private static float[] ReadVector(JsonElement embedding)
    {
        if (embedding.ValueKind != JsonValueKind.Array || embedding.GetArrayLength() == 0)
        {
            throw new EmbeddingException("llama.cpp embeddings returned an empty or malformed vector.");
        }

        var vector = new float[embedding.GetArrayLength()];
        var position = 0;
        foreach (var value in embedding.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetSingle(out vector[position]))
            {
                throw new EmbeddingException("llama.cpp embeddings returned a non-numeric vector value.");
            }

            position++;
        }

        return vector;
    }

    private sealed record EmbeddingRequestBody(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("input")] string[] Input);
}
