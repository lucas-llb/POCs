using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using OfficeAttendant.Tests.Support;

namespace OfficeAttendant.Tests;

public sealed class LlamaCppEmbedderTests
{
    [Fact]
    public async Task BatchesInputsAndReturnsVectorsInInputOrder()
    {
        var handler = new StubHttpHandler(EchoReversed);
        var embedder = new LlamaCppEmbedder(new HttpClient(handler), "http://embeddings:8080/v1", "bge-m3", NullLogger<LlamaCppEmbedder>.Instance);
        var texts = Enumerable.Range(0, 20).Select(n => $"text {n}").ToList();

        var vectors = await embedder.EmbedAsync(texts);

        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, r => Assert.Equal("http://embeddings:8080/v1/embeddings", r.Url.ToString()));
        var bodies = handler.Requests.Select(r => JsonDocument.Parse(r.Body).RootElement).ToList();
        Assert.Equal([16, 4], bodies.Select(b => b.GetProperty("input").GetArrayLength()));
        Assert.All(bodies, b => Assert.Equal("bge-m3", b.GetProperty("model").GetString()));

        Assert.Equal(20, vectors.Count);
        for (var n = 0; n < vectors.Count; n++)
        {
            Assert.Equal([(float)n, 1f], vectors[n]);
        }
    }

    [Fact]
    public async Task HttpErrorRaisesEmbeddingException()
    {
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("boom") });
        var embedder = new LlamaCppEmbedder(new HttpClient(handler), "http://embeddings:8080/v1", "bge-m3", NullLogger<LlamaCppEmbedder>.Instance);

        await Assert.ThrowsAsync<EmbeddingException>(() => embedder.EmbedAsync(["text"]));
    }

    // Answers every input "text N" with the vector [N, 1], listing the data entries in reverse order.
    private static HttpResponseMessage EchoReversed(HttpRequestMessage request)
    {
        using var body = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
        var data = body.RootElement.GetProperty("input").EnumerateArray()
            .Select((text, index) => new
            {
                index,
                embedding = new[] { float.Parse(text.GetString()!.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture), 1f },
            })
            .Reverse()
            .ToList();
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { data }), Encoding.UTF8, "application/json"),
        };
    }
}
