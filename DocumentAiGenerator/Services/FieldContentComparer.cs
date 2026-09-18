using System.Text.Json;
using System.Text.RegularExpressions;

namespace DocumentAiGenerator.Services;

/// <summary>
/// 006: compares field content by meaning instead of by string. The section builder writes tables as Markdown and lists
/// as lines, while the editor saves both as JSON — so an agent draft re-saved without changes must not count as a BA edit.
/// </summary>
public static class FieldContentComparer
{
    private const char CellSeparator = '';

    private static readonly Regex LeadingHeadings = new(@"^(?:#{1,6}[^\n]*(?:\n+|$))+", RegexOptions.Compiled);
    private static readonly Regex HeadingLine = new(@"^\s*#{1,6}\s", RegexOptions.Compiled);
    private static readonly Regex ListMarker = new(@"^\s*(?:\d+\s*[.)\-]|[-*•])\s+", RegexOptions.Compiled);
    private static readonly Regex SeparatorCell = new(@"^:?-{3,}:?$", RegexOptions.Compiled);
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

    public static bool AreEquivalent(string? left, string? right) => Canonical(left).SequenceEqual(Canonical(right));

    /// <summary>True when the value carries no content: blank text, "[]", [""], an empty table, or a list truncated to "[".</summary>
    public static bool IsEmpty(string? content)
    {
        var text = (content ?? string.Empty).Trim();
        return text.Length == 0 || text == "[" || Canonical(text).Count == 0;
    }

    /// <summary>One entry per table row (cells joined) or per list item / text line, whitespace-normalized.</summary>
    private static List<string> Canonical(string? content)
    {
        // Leading Markdown headings repeat the field label; they are not content.
        var text = LeadingHeadings.Replace((content ?? string.Empty).Replace("\r\n", "\n").Trim(), string.Empty).Trim();
        if (text.Length == 0) return new List<string>();

        if (text.StartsWith('[') && TryReadJson(text, out var jsonEntries)) return jsonEntries;

        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (lines.Count > 1 && lines.All(l => l.StartsWith('|')))
        {
            // Markdown table: drop the separator row and the header row (JSON rows carry no header).
            return lines
                .Select(l => l.Trim('|').Split('|').Select(Normalize).ToList())
                .Where(cells => !cells.All(c => SeparatorCell.IsMatch(c)))
                .Skip(1)
                .Select(JoinRow)
                .Where(row => row.Length > 0)
                .ToList();
        }

        return lines.Select(l => Normalize(ListMarker.Replace(l, string.Empty))).Where(l => l.Length > 0).ToList();
    }

    private static bool TryReadJson(string text, out List<string> entries)
    {
        entries = new List<string>();
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return false;

            foreach (var item in document.RootElement.EnumerateArray())
            {
                var entry = item.ValueKind switch
                {
                    JsonValueKind.Object => JoinRow(item.EnumerateObject().Select(p => Normalize(ReadScalar(p.Value))).ToList()),
                    // A heading saved as a list item («## الأهداف») repeats the field label; it is not content.
                    JsonValueKind.String when HeadingLine.IsMatch(item.GetString() ?? string.Empty) => string.Empty,
                    JsonValueKind.String => Normalize(ListMarker.Replace(item.GetString() ?? string.Empty, string.Empty)),
                    _ => Normalize(item.GetRawText())
                };
                if (entry.Length > 0) entries.Add(entry);
            }
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string ReadScalar(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();

    /// <summary>Trailing empty cells are ignored so a sparse Markdown row matches a JSON row that lists every column.</summary>
    private static string JoinRow(List<string> cells)
    {
        var last = cells.FindLastIndex(c => c.Length > 0);
        return last < 0 ? string.Empty : string.Join(CellSeparator, cells.Take(last + 1));
    }

    private static string Normalize(string value) => Whitespace.Replace(value.Trim(), " ");
}
