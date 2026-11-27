using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace OfficeAttendant;

/// <summary>
/// Keyword-bucket embedder for tests and the fake backend. It loads no model and matches only shared keywords.
/// Each token adds 1 to the bucket picked by its SHA-256 hash, and the vector is then L2-normalized.
/// </summary>
public sealed partial class HashingEmbedder : IEmbedder
{
    private static readonly HashSet<string> Stopwords = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "of", "to", "in", "on", "at", "for", "and", "or", "is", "are",
        "do", "does", "what", "which", "how", "where", "when", "much", "many", "i", "you",
        "your", "can", "with",
    };

    private readonly int _dimension;

    public HashingEmbedder(int dimension = 512)
    {
        if (dimension <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dimension), "The dimension must be positive.");
        }

        _dimension = dimension;
    }

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<float[]> vectors = texts.Select(Vectorize).ToList();
        return Task.FromResult(vectors);
    }

    private float[] Vectorize(string text)
    {
        var vector = new float[_dimension];
        foreach (Match match in TokenPattern().Matches(Normalize(text)))
        {
            if (Stopwords.Contains(match.Value))
            {
                continue;
            }

            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(match.Value));
            var bucket = BinaryPrimitives.ReadUInt64BigEndian(hash) % (ulong)_dimension;
            vector[bucket] += 1f;
        }

        var squaredSum = vector.Sum(v => (double)v * v);
        if (squaredSum == 0)
        {
            return vector;
        }

        var length = Math.Sqrt(squaredSum);
        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] = (float)(vector[i] / length);
        }

        return vector;
    }

    private static string Normalize(string text)
    {
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormKD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    [GeneratedRegex(@"\w+")]
    private static partial Regex TokenPattern();
}

/// <summary>Returns a canned reply and records a copy of every message list it receives.</summary>
public sealed class FakeChatClient : IChatClient
{
    private readonly string _reply;

    public FakeChatClient(string reply = "Simulated answer (fake mode).")
    {
        _reply = reply;
    }

    public List<IReadOnlyList<ChatMessage>> Calls { get; } = [];

    public Task<string> CompleteAsync(IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add(messages.ToList());
        return Task.FromResult(_reply);
    }
}
