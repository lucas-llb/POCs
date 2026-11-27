using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OfficeAttendant;

/// <summary>
/// Splits the knowledge markdown file into retrievable chunks: one per "## " section,
/// with long sections packed paragraph by paragraph into parts that fit a size limit.
/// </summary>
public static partial class KnowledgeChunker
{
    public const int DefaultMaxChars = 1200;

    /// <summary>Reads the file as UTF-8 and returns its chunks, in document order.</summary>
    public static IReadOnlyList<Chunk> Load(string path, int maxChars = DefaultMaxChars)
    {
        if (maxChars <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxChars), "The size limit must be positive.");
        }

        var markdown = File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n", StringComparison.Ordinal);
        var chunks = new List<Chunk>();
        var counters = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var (title, body) in ParseSections(markdown, Path.GetFileNameWithoutExtension(path)))
        {
            if (body.Length == 0)
            {
                continue;
            }

            var slug = Slugify(title);
            foreach (var part in SplitBody(body, maxChars))
            {
                counters[slug] = counters.GetValueOrDefault(slug) + 1;
                chunks.Add(new Chunk($"{slug}-{counters[slug]}", title, $"{title}\n{part}"));
            }
        }

        return chunks;
    }

    /// <summary>Lowercase ASCII slug of a title: marks stripped, other runs replaced by "-". Empty results become "section".</summary>
    public static string Slugify(string title)
    {
        var decomposed = title.ToLowerInvariant().Normalize(NormalizationForm.FormKD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (char.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(character);
            }
        }

        var slug = NonSlugRun().Replace(builder.ToString(), "-").Trim('-');
        return slug.Length == 0 ? "section" : slug;
    }

    private static List<(string Title, string Body)> ParseSections(string markdown, string fallbackTitle)
    {
        var titleMatch = DocumentTitle().Match(markdown);
        var documentTitle = titleMatch.Success ? titleMatch.Groups[1].Value : fallbackTitle;
        var sectionMatches = SectionHeading().Matches(markdown);
        var sections = new List<(string, string)>();

        if (sectionMatches.Count == 0)
        {
            var body = DocumentTitle().Replace(markdown, string.Empty, 1).Trim();
            if (body.Length > 0)
            {
                sections.Add((documentTitle, body));
            }

            return sections;
        }

        var preamble = DocumentTitle().Replace(markdown[..sectionMatches[0].Index], string.Empty, 1).Trim();
        if (preamble.Length > 0)
        {
            sections.Add((documentTitle, preamble));
        }

        for (var i = 0; i < sectionMatches.Count; i++)
        {
            var match = sectionMatches[i];
            var end = i + 1 < sectionMatches.Count ? sectionMatches[i + 1].Index : markdown.Length;
            var bodyStart = match.Index + match.Length;
            sections.Add((match.Groups[1].Value, markdown[bodyStart..end].Trim()));
        }

        return sections;
    }

    private static List<string> SplitBody(string body, int maxChars)
    {
        if (body.Length <= maxChars)
        {
            return [body];
        }

        var parts = new List<string>();
        var current = string.Empty;
        foreach (var rawParagraph in BlankLines().Split(body))
        {
            var paragraph = rawParagraph.Trim();
            if (paragraph.Length == 0)
            {
                continue;
            }

            if (current.Length == 0)
            {
                current = paragraph;
            }
            else if (current.Length + 2 + paragraph.Length > maxChars)
            {
                parts.Add(current);
                current = paragraph;
            }
            else
            {
                current = $"{current}\n\n{paragraph}";
            }
        }

        if (current.Length > 0)
        {
            parts.Add(current);
        }

        return parts;
    }

    [GeneratedRegex(@"^## +(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex SectionHeading();

    [GeneratedRegex(@"^# +(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex DocumentTitle();

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex BlankLines();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlugRun();
}
