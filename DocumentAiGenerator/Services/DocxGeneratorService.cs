using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using Microsoft.Extensions.Options;
using Syncfusion.DocIO;
using Syncfusion.DocIO.DLS;
using Syncfusion.DocIORenderer;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DocumentAiGenerator.Services
{
    public class DocxGeneratorService : IDocxGeneratorService
    {
        private readonly GeneratedDocumentRepository _documentRepository;
        private readonly IWebHostEnvironment _environment;
        private readonly DocxSettings _settings;
        private readonly ILogger<DocxGeneratorService> _logger;

        public DocxGeneratorService(
            GeneratedDocumentRepository documentRepository,
            IWebHostEnvironment environment,
            IOptions<DocxSettings> settings,
            ILogger<DocxGeneratorService> logger)
        {
            _documentRepository = documentRepository;
            _environment = environment;
            _settings = settings.Value;
            _logger = logger;
        }

        // ── T029: Load template and build document ────────────────────────────

        public async Task<byte[]> GenerateDocxAsync(string sessionId, DocxGenerationOptions options)
        {
            _logger.LogInformation("Generating DOCX for session {SessionId}", sessionId);

            var fields = (await _documentRepository.GetGeneratedFieldsAsync(sessionId)).ToList();

            using var document = LoadOrCreateTemplate(options.TemplatePath);

            // Replace cover-page placeholders
            var doc = await _documentRepository.GetDocumentBySessionIdAsync(sessionId);
            var projectName = doc?.Title ?? sessionId;
            ReplacePlaceholders(document, new Dictionary<string, string>
            {
                { "{{ProjectName}}", projectName },
                { "{{Date}}", DateTime.Now.ToString("yyyy-MM-dd") },
                { "{{Version}}", "1.0" }
            });

            // Remove placeholder content (clear body after cover page section if using TOC placeholder)
            // Build sections from fields grouped by section
            var sections = fields
                .Where(f => !string.IsNullOrWhiteSpace(f.AiEnhancedValue ?? f.FieldValue))
                .GroupBy(f => f.SectionName ?? "General")
                .ToList();

            // T031: Ensure TOC is first, then add body content
            WSection? bodySection = document.Sections.Count > 1
                ? document.Sections[1]
                : document.Sections[0];

            // Clear content placeholder paragraph if any
            foreach (WSection sec in document.Sections)
            {
                var placeholderParas = sec.Body.Paragraphs
                    .Cast<WParagraph>()
                    .Where(p => p.Text.Contains("{{Content}}"))
                    .ToList();
                foreach (var p in placeholderParas)
                    sec.Body.ChildEntities.Remove(p);
            }

            foreach (var sectionGroup in sections)
            {
                // Add Heading 1 for section
                var heading = bodySection.AddParagraph();
                heading.ApplyStyle(BuiltinStyle.Heading1);
                heading.AppendText(sectionGroup.Key);

                foreach (var field in sectionGroup)
                {
                    var content = field.AiEnhancedValue ?? field.FieldValue ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(content)) continue;

                    // Field sub-heading
                    var subHeading = bodySection.AddParagraph();
                    subHeading.ApplyStyle(BuiltinStyle.Heading2);
                    subHeading.AppendText(field.DisplayName);

                    // Detect structured content: JSON array, markdown table, or plain text
                    if (IsJsonArray(content))
                    {
                        AppendJsonStructured(bodySection, content);
                    }
                    else if (IsMarkdownTable(content))
                    {
                        AppendMarkdownTable(bodySection, content);
                    }
                    else
                    {
                        var para = bodySection.AddParagraph();
                        para.AppendText(content);
                    }
                }
            }

            // T031: Update TOC
            if (options.IncludeToc)
            {
                document.UpdateTableOfContents();
            }

            // T080: Warn if document exceeds 20 MB
            using var docStream = new MemoryStream();
            document.Save(docStream, FormatType.Docx);
            var bytes = docStream.ToArray();

            if (bytes.Length > 20 * 1024 * 1024)
            {
                _logger.LogWarning("Generated DOCX for session {SessionId} exceeds 20 MB ({Size} bytes)", sessionId, bytes.Length);
            }

            return bytes;
        }

        // ── T032: PDF export ──────────────────────────────────────────────────

        public async Task<byte[]> GeneratePdfAsync(string sessionId, DocxGenerationOptions options)
        {
            _logger.LogInformation("Generating PDF for session {SessionId}", sessionId);

            var docxBytes = await GenerateDocxAsync(sessionId, options);

            using var docxStream = new MemoryStream(docxBytes);
            using var document = new WordDocument(docxStream, FormatType.Docx);
            using var renderer = new DocIORenderer();
            using var pdfDoc = renderer.ConvertToPDF(document);
            using var pdfStream = new MemoryStream();
            pdfDoc.Save(pdfStream);

            return pdfStream.ToArray();
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private WordDocument LoadOrCreateTemplate(string? templatePath)
        {
            var path = templatePath ?? _settings.TemplatePath;
            var fullPath = Path.Combine(_environment.ContentRootPath, path);

            if (File.Exists(fullPath))
            {
                using var stream = File.OpenRead(fullPath);
                return new WordDocument(stream, FormatType.Docx);
            }

            // T027: Create a basic template programmatically if physical file doesn't exist
            _logger.LogWarning("Template file not found at {Path}. Creating a default template.", fullPath);
            return CreateDefaultTemplate();
        }

        private static WordDocument CreateDefaultTemplate()
        {
            var document = new WordDocument();

            // Cover page section
            var coverSection = document.AddSection() as WSection;
            var titlePara = coverSection!.AddParagraph();
            titlePara.ApplyStyle(BuiltinStyle.Title);
            titlePara.AppendText("{{ProjectName}}");

            var datePara = coverSection.AddParagraph();
            datePara.AppendText("Date: {{Date}}  |  Version: {{Version}}");

            // TOC section
            var tocSection = document.AddSection() as WSection;
            var tocPara = tocSection!.AddParagraph() as WParagraph;
            tocPara?.ApplyStyle(BuiltinStyle.Heading1);
            tocPara?.AppendText("Table of Contents");
            var tocPlaceholder = tocSection.AddParagraph() as WParagraph;
            tocPlaceholder?.AppendTOC(1, 3);

            // Body section
            document.AddSection();

            // Header & footer
            if (document.Sections.Count > 0)
            {
                AddHeaderFooter(document.Sections[0] as WSection);
            }

            return document;
        }

        private static void AddHeaderFooter(WSection? section)
        {
            if (section == null) return;

            // Header
            var header = section.HeadersFooters.Header;
            var headerPara = header.AddParagraph() as WParagraph;
            headerPara?.AppendText("Business Requirements Document");

            // Footer with page number
            var footer = section.HeadersFooters.Footer;
            var footerPara = footer.AddParagraph() as WParagraph;
            footerPara?.AppendText("Page ");
            footerPara?.AppendField("PAGE", FieldType.FieldPage);
            footerPara?.AppendText(" of ");
            footerPara?.AppendField("NUMPAGES", FieldType.FieldNumPages);
        }

        private static void ReplacePlaceholders(WordDocument document, Dictionary<string, string> replacements)
        {
            foreach (var (find, replace) in replacements)
            {
                document.Replace(find, replace, false, true);
            }
        }

        // T030: Markdown table detection and rendering
        private static bool IsMarkdownTable(string content)
        {
            return content.Contains('|') && Regex.IsMatch(content, @"^\|[-\s|]+\|$", RegexOptions.Multiline);
        }

        private static void AppendMarkdownTable(WSection section, string markdown)
        {
            var lines = markdown.Split('\n')
                .Select(l => l.Trim())
                .Where(l => l.StartsWith('|') && l.EndsWith('|'))
                .ToList();

            if (lines.Count < 2) return;

            // Parse header and rows (skip separator line)
            var headerCells = ParseTableRow(lines[0]);
            var dataRows = lines.Skip(2) // skip header separator
                .Select(ParseTableRow)
                .Where(r => r.Length == headerCells.Length)
                .ToList();

            var table = section.AddTable() as WTable;
            if (table == null) return;

            // Header row
            table.ResetCells(dataRows.Count + 1, headerCells.Length);

            var headerRow = table.Rows[0];
            for (int c = 0; c < headerCells.Length; c++)
            {
                var cell = headerRow.Cells[c];
                var para = cell.AddParagraph() as WParagraph;
                para?.AppendText(headerCells[c]);
                // Bold header
                if (para?.Items[0] is WTextRange tr) tr.CharacterFormat.Bold = true;
            }

            // Data rows
            for (int r = 0; r < dataRows.Count; r++)
            {
                var row = table.Rows[r + 1];
                for (int c = 0; c < dataRows[r].Length && c < headerCells.Length; c++)
                {
                    var cell = row.Cells[c];
                    (cell.AddParagraph() as WParagraph)?.AppendText(dataRows[r][c]);
                }
            }
        }

        private static string[] ParseTableRow(string line) =>
            line.Trim('|').Split('|').Select(c => c.Trim()).ToArray();

        // ── JSON structured value detection and rendering ────────────────────

        private static bool IsJsonArray(string content)
        {
            var trimmed = content.Trim();
            return trimmed.StartsWith('[') && trimmed.EndsWith(']');
        }

        private static void AppendJsonStructured(WSection section, string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var arr = doc.RootElement;
                if (arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() == 0)
                {
                    var para = section.AddParagraph();
                    para.AppendText(json);
                    return;
                }

                var first = arr[0];

                // Simple string array → bullet list
                if (first.ValueKind == JsonValueKind.String)
                {
                    AppendStringArrayAsList(section, arr);
                    return;
                }

                // Array of objects — detect if procedure instances (has nested JSON) or flat table
                if (first.ValueKind == JsonValueKind.Object)
                {
                    bool hasNestedJson = HasNestedJsonValues(first);
                    if (hasNestedJson)
                    {
                        // Render as procedure sub-sections
                        AppendProcedureInstances(section, arr);
                    }
                    else
                    {
                        // Render as flat Word table
                        AppendObjectArrayAsTable(section, arr);
                    }
                }
            }
            catch (JsonException)
            {
                var para = section.AddParagraph();
                para.AppendText(json);
            }
        }

        private static bool HasNestedJsonValues(JsonElement obj)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    var val = prop.Value.GetString()?.Trim() ?? "";
                    if (val.StartsWith('[') || val.StartsWith('{'))
                    {
                        try { JsonDocument.Parse(val); return true; }
                        catch { /* not JSON */ }
                    }
                }
            }
            return false;
        }

        private static void AppendStringArrayAsList(WSection section, JsonElement arr)
        {
            foreach (var item in arr.EnumerateArray())
            {
                var text = item.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    var listPara = section.AddParagraph();
                    listPara.ApplyStyle(BuiltinStyle.ListBullet);
                    listPara.AppendText(text);
                }
            }
        }

        // Well-known Arabic procedure sub-field names that indicate the title
        private static readonly string[] ProcedureTitleKeys =
            ["اسم الإجراء", "procedure_name", "الاسم", "name", "العنوان", "title"];

        // Sub-fields that are the title — skip them as separate headings
        private static readonly HashSet<string> ProcedureSkipKeys =
            new(ProcedureTitleKeys, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Render procedure card instances as Heading2 sub-sections, each with nested content.
        /// </summary>
        private static void AppendProcedureInstances(WSection section, JsonElement arr)
        {
            int index = 0;
            foreach (var instance in arr.EnumerateArray())
            {
                index++;
                if (instance.ValueKind != JsonValueKind.Object) continue;

                // Find procedure title — prefer "اسم الإجراء" key, then first short text
                string title = $"إجراء {index}";
                foreach (var titleKey in ProcedureTitleKeys)
                {
                    if (instance.TryGetProperty(titleKey, out var tv) && tv.ValueKind == JsonValueKind.String)
                    {
                        var val = tv.GetString()?.Trim() ?? "";
                        if (!string.IsNullOrEmpty(val)) { title = val; break; }
                    }
                }

                // Heading2: procedure title
                var heading = section.AddParagraph();
                heading.ApplyStyle(BuiltinStyle.Heading2);
                heading.AppendText($"إجراء ({index}): {title}");

                // Render each sub-field (skip the title field itself)
                foreach (var prop in instance.EnumerateObject())
                {
                    if (ProcedureSkipKeys.Contains(prop.Name)) continue;

                    var propName = prop.Name;
                    var propVal = prop.Value.ValueKind == JsonValueKind.String
                        ? prop.Value.GetString() ?? ""
                        : prop.Value.GetRawText();

                    if (string.IsNullOrWhiteSpace(propVal) || propVal == "null") continue;

                    // Sub-heading (Heading3) for all sub-fields except workflow diagram
                    var isMermaid = IsMermaidContent(propVal);

                    var subHeading = section.AddParagraph();
                    subHeading.ApplyStyle(BuiltinStyle.Heading3);
                    subHeading.AppendText(propName);

                    if (isMermaid)
                    {
                        AppendMermaidBlock(section, propVal);
                        continue;
                    }

                    // Try to parse sub-value as JSON for nested rendering
                    var trimmedVal = propVal.Trim();
                    if (trimmedVal.StartsWith('['))
                    {
                        try
                        {
                            using var subDoc = JsonDocument.Parse(trimmedVal);
                            var subArr = subDoc.RootElement;
                            if (subArr.ValueKind == JsonValueKind.Array && subArr.GetArrayLength() > 0)
                            {
                                var subFirst = subArr[0];
                                if (subFirst.ValueKind == JsonValueKind.String)
                                    AppendStringArrayAsList(section, subArr);
                                else if (subFirst.ValueKind == JsonValueKind.Object)
                                    AppendObjectArrayAsTable(section, subArr);
                                else
                                {
                                    var p = section.AddParagraph();
                                    p.AppendText(propVal);
                                }
                                continue;
                            }
                        }
                        catch { /* not JSON, render as text */ }
                    }

                    // Plain text (possibly multi-line)
                    foreach (var line in propVal.Split('\n'))
                    {
                        var lineTrimmed = line.Trim();
                        if (string.IsNullOrEmpty(lineTrimmed)) continue;
                        var para = section.AddParagraph();
                        para.AppendText(lineTrimmed);
                    }
                }

                // Visual separator between procedures
                section.AddParagraph();
            }
        }

        private static bool IsMermaidContent(string text)
        {
            var t = text.Trim();
            return t.StartsWith("flowchart ") || t.StartsWith("graph ") ||
                   t.StartsWith("sequenceDiagram") || t.StartsWith("stateDiagram") ||
                   t.Contains("flowchart TD") || t.Contains("flowchart LR");
        }

        private static void AppendMermaidBlock(WSection section, string mermaidCode)
        {
            // Note line
            var notePara = section.AddParagraph();
            var noteRun = notePara.AppendText("[ مخطط سير العمل — Mermaid Diagram ]");
            noteRun.CharacterFormat.Italic = true;
            noteRun.CharacterFormat.Bold = true;
            noteRun.CharacterFormat.FontSize = 10;

            var hintPara = section.AddParagraph();
            var hintRun = hintPara.AppendText("للعرض المرئي: افتح mermaid.live والصق الكود أدناه");
            hintRun.CharacterFormat.Italic = true;
            hintRun.CharacterFormat.FontSize = 9;
            hintRun.CharacterFormat.TextColor = Syncfusion.Drawing.Color.FromArgb(100, 116, 139);

            // Code block (each line as monospace paragraph)
            foreach (var line in mermaidCode.TrimStart().Split('\n'))
            {
                var codePara = section.AddParagraph();
                var codeRun = codePara.AppendText(line.TrimEnd());
                codeRun.CharacterFormat.FontName = "Courier New";
                codeRun.CharacterFormat.FontSize = 8;
            }
        }

        /// <summary>
        /// Render a flat array of JSON objects as a Word table.
        /// </summary>
        private static void AppendObjectArrayAsTable(WSection section, JsonElement arr)
        {
            var first = arr[0];
            var columns = new List<string>();
            foreach (var prop in first.EnumerateObject())
                columns.Add(prop.Name);

            if (columns.Count == 0) return;

            var dataRows = new List<string[]>();
            foreach (var row in arr.EnumerateArray())
            {
                var cells = columns.Select(col =>
                {
                    if (!row.TryGetProperty(col, out var cell)) return "";
                    if (cell.ValueKind == JsonValueKind.String) return cell.GetString() ?? "";
                    if (cell.ValueKind == JsonValueKind.Array)
                    {
                        var items = new List<string>();
                        foreach (var sub in cell.EnumerateArray())
                            items.Add(sub.ValueKind == JsonValueKind.String ? sub.GetString() ?? "" : sub.ToString());
                        return string.Join("; ", items);
                    }
                    return cell.ToString();
                }).ToArray();
                dataRows.Add(cells);
            }

            var table = section.AddTable() as WTable;
            if (table == null) return;

            table.ResetCells(dataRows.Count + 1, columns.Count);

            // Header row
            var headerRow = table.Rows[0];
            for (int c = 0; c < columns.Count; c++)
            {
                var cell = headerRow.Cells[c];
                var para = cell.AddParagraph() as WParagraph;
                para?.AppendText(columns[c]);
                if (para?.Items[0] is WTextRange tr) tr.CharacterFormat.Bold = true;
            }

            // Data rows
            for (int r = 0; r < dataRows.Count; r++)
            {
                var row = table.Rows[r + 1];
                for (int c = 0; c < dataRows[r].Length && c < columns.Count; c++)
                {
                    var cell = row.Cells[c];
                    (cell.AddParagraph() as WParagraph)?.AppendText(dataRows[r][c]);
                }
            }
        }
    }

}
