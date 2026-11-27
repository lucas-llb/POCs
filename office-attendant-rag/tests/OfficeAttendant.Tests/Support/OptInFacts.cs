using Xunit.Abstractions;
using Xunit.Sdk;

namespace OfficeAttendant.Tests.Support;

/// <summary>A live Gemma test. It is skipped unless RUN_GEMMA_TESTS is "1" and carries Category=Gemma.</summary>
[TraitDiscoverer("OfficeAttendant.Tests.Support.GemmaTraitDiscoverer", "OfficeAttendant.Tests")]
public sealed class GemmaFactAttribute : FactAttribute, ITraitAttribute
{
    public GemmaFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("RUN_GEMMA_TESTS") != "1")
        {
            Skip = "Set RUN_GEMMA_TESTS=1 to run the live Gemma test.";
        }
    }
}

/// <summary>A test against a running Qdrant server. It is skipped unless QDRANT_TEST_URL is set and carries Category=QdrantServer.</summary>
[TraitDiscoverer("OfficeAttendant.Tests.Support.QdrantServerTraitDiscoverer", "OfficeAttendant.Tests")]
public sealed class QdrantServerFactAttribute : FactAttribute, ITraitAttribute
{
    public QdrantServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("QDRANT_TEST_URL")))
        {
            Skip = "Set QDRANT_TEST_URL to run the Qdrant server test.";
        }
    }
}

public sealed class GemmaTraitDiscoverer : ITraitDiscoverer
{
    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute) =>
        [new KeyValuePair<string, string>("Category", "Gemma")];
}

public sealed class QdrantServerTraitDiscoverer : ITraitDiscoverer
{
    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute) =>
        [new KeyValuePair<string, string>("Category", "QdrantServer")];
}
