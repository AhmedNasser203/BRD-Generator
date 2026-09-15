// Smoke test for SanitizeEnhancedValue (regex fallback path).
// Run: dotnet script smoke_sanitize.csx
// Or call methods inline; assertions print PASS/FAIL.

using System.Text.Json;

string? ExtractWrapperByRegex(string raw)
{
    foreach (var key in new[] { "enhancedValue", "output" })
    {
        var pattern = "\"" + key + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"";
        var m = System.Text.RegularExpressions.Regex.Match(raw, pattern,
            System.Text.RegularExpressions.RegexOptions.Singleline);
        if (m.Success)
        {
            return m.Groups[1].Value
                .Replace("\\n", "\n").Replace("\\r", "\r").Replace("\\t", "\t")
                .Replace("\\\"", "\"").Replace("\\\\", "\\");
        }
    }
    return null;
}

string Sanitize(string value)
{
    if (string.IsNullOrWhiteSpace(value)) return value;
    var trimmed = value.TrimStart();
    if (!trimmed.StartsWith('{') && !trimmed.StartsWith('[')) return value;

    for (var depth = 0; depth < 3; depth++)
    {
        JsonDocument? doc;
        try { doc = JsonDocument.Parse(value); }
        catch { return ExtractWrapperByRegex(value) ?? value; }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
            {
                value = root[0].GetRawText(); continue;
            }
            if (root.ValueKind != JsonValueKind.Object) return value;

            if (root.TryGetProperty("enhancedValue", out var ev))
            {
                if (ev.ValueKind == JsonValueKind.String) return ev.GetString() ?? value;
                return ev.GetRawText();
            }
            if (root.TryGetProperty("output", out var op))
            {
                if (op.ValueKind == JsonValueKind.String)
                {
                    var s = op.GetString() ?? "";
                    var st = s.TrimStart();
                    if (st.StartsWith('{') || st.StartsWith('[')) { value = s; continue; }
                    return s;
                }
                if (op.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                { value = op.GetRawText(); continue; }
            }
            if (root.TryGetProperty("data", out var data) &&
                data.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
            { value = data.GetRawText(); continue; }
            return value;
        }
    }
    return value;
}

void Check(string label, string input, string expectedContains)
{
    var got = Sanitize(input);
    var ok = got != null && got.Contains(expectedContains) && !got.StartsWith("{") && !got.StartsWith("[");
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {label}");
    if (!ok) Console.WriteLine($"  expected to contain: {expectedContains}\n  got: {got}");
}

Console.WriteLine("=== Sanitize smoke ===");

// 1. clean enhancedValue wrapper
Check("clean enhancedValue", "{\"enhancedValue\":\"hello world\",\"contradictions\":[],\"suggestions\":[]}", "hello world");

// 2. output stringified wrapper
Check("output as stringified wrapper", "{\"output\":\"{\\\"enhancedValue\\\":\\\"nested\\\"}\"}", "nested");

// 3. array wrapper
Check("array wrapper", "[{\"enhancedValue\":\"arr text\"}]", "arr text");

// 4. malformed JSON with unescaped quote inside enhancedValue — regex fallback path
Check("malformed unescaped quote", "{\"enhancedValue\":\"text with \"unescaped\" quote\",\"contradictions\":[]}", "text with");

// 5. malformed with newline (control char) inside string
Check("malformed control char", "{\"enhancedValue\":\"line1\nline2\",\"contradictions\":[]}", "line1");

// 6. plain text (not json) — pass-through
var plain = "ليس json عادي";
var sp = Sanitize(plain);
Console.WriteLine($"[{(sp == plain ? "PASS" : "FAIL")}] plain text passthrough");

// 7. data envelope -> object containing enhancedValue
Check("data envelope", "{\"data\":{\"enhancedValue\":\"inside data\"}}", "inside data");

Console.WriteLine("=== Done ===");
