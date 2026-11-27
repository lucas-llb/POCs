using OfficeAttendant.Tests.Support;

namespace OfficeAttendant.Tests;

public class ChunkingTests
{
    private static readonly string[] SeedTitles =
    [
        "About",
        "Address and directions",
        "Opening hours",
        "Services",
        "Team",
        "Prices and payment methods",
        "Booking",
        "Cancellations and lateness",
        "Required documents",
        "Contact",
        "Frequently asked questions",
    ];

    [Fact]
    public void Seed_file_gives_one_chunk_per_section()
    {
        var chunks = KnowledgeChunker.Load(TestPaths.Knowledge);

        Assert.Equal(SeedTitles, chunks.Select(chunk => chunk.Title));
        Assert.All(chunks, chunk => Assert.StartsWith(chunk.Title + "\n", chunk.Text, StringComparison.Ordinal));
        Assert.Equal(chunks.Count, chunks.Select(chunk => chunk.Id).Distinct().Count());
        Assert.Contains("opening-hours-1", chunks.Select(chunk => chunk.Id));

        var hours = chunks.Single(chunk => chunk.Id == "opening-hours-1");
        Assert.Contains("8am to 6pm", hours.Text, StringComparison.Ordinal);
        Assert.Contains("8am to 12pm", hours.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Long_section_is_packed_into_parts_that_fit_the_limit()
    {
        var paragraphs = Enumerable.Range(1, 8)
            .Select(n => $"Paragraph {n}: " + string.Join(' ', Enumerable.Repeat("text", 48)))
            .ToList();
        Assert.All(paragraphs, paragraph => Assert.InRange(paragraph.Length, 240, 260));

        var path = Path.Combine(Path.GetTempPath(), $"chunking-{Guid.NewGuid():N}.md");
        File.WriteAllText(path, "# Document\n\n## Long\n" + string.Join("\n\n", paragraphs) + "\n");
        try
        {
            var chunks = KnowledgeChunker.Load(path);

            Assert.True(chunks.Count > 1);
            Assert.All(chunks, chunk => Assert.Equal("Long", chunk.Title));
            Assert.Equal(Enumerable.Range(1, chunks.Count).Select(n => $"long-{n}"), chunks.Select(chunk => chunk.Id));

            var bodies = chunks.Select(chunk => chunk.Text["Long\n".Length..]).ToList();
            Assert.All(bodies, body => Assert.True(body.Length <= 1200));
            Assert.Equal(string.Join("\n\n", paragraphs), string.Join("\n\n", bodies));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
