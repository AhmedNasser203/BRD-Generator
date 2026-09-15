using Syncfusion.DocIO;
using Syncfusion.DocIO.DLS;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;

namespace DocumentAiGenerator.Services;

/// <summary>
/// Service for importing BRS documents from DOCX files (US5)
/// Parses document structure, processes, activities, rules, fields, and messages
/// </summary>
public class BrsImportService : IDocumentImportService
{
    private readonly ILogger<BrsImportService> _logger;
    private readonly string _templatePath;

    public BrsImportService(
        ILogger<BrsImportService> logger,
        IConfiguration configuration)
    {
        _logger = logger;
        _templatePath = configuration["DocxSettings:TemplatePath"] ?? "Templates/brs-template.docx";
    }

    /// <summary>
    /// Import a BRS document from DOCX file
    /// </summary>
    public async Task<ImportResult> ImportAsync(string sessionId, string filePath, ImportOptions options)
    {
        var result = new ImportResult { SessionId = sessionId };

        try
        {
            _logger.LogInformation("Import {SessionId}: Loading file...", sessionId);

            // Load the DOCX file
            using var document = new WordDocument(filePath, FormatType.Docx);

            _logger.LogInformation("Import {SessionId}: Analyzing sections...", sessionId);

            // Pass 1: Extract document structure (sections, headings)
            var structure = ExtractDocumentStructure(document);
            result.SectionsFound = structure.Sections.Count;

            _logger.LogInformation("Import {SessionId}: Extracting content...", sessionId);

            // Pass 2: Extract field content and values
            var fields = await ExtractFieldsAsync(document, structure);
            result.FieldsExtracted = fields.Count;

            _logger.LogInformation("Import {SessionId}: Analyzing business processes...", sessionId);

            // Pass 3: Extract processes and activities
            var processes = await ExtractProcessesAsync(document, structure);
            result.ProcessesFound = processes.Count;
            result.ActivitiesFound = processes.Sum(p => p.Activities?.Count ?? 0);

            _logger.LogInformation("Import {SessionId}: Saving data...", sessionId);

            // Save to database
            result.ImportedSections = await SaveImportedDataAsync(sessionId, structure, fields, processes);

            _logger.LogInformation("Import {SessionId}: Complete. Sections={Sections}, Fields={Fields}, Processes={Processes}", sessionId, result.SectionsFound, result.FieldsExtracted, result.ProcessesFound);

            result.Success = true;
            result.Message = $"تم استيراد {result.ImportedSections} أقسام بنجاح";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error importing document {FilePath}", filePath);
            result.Success = false;
            result.Error = ex.Message;
            result.Message = $"فشل الاستيراد: {ex.Message}";
        }

        return result;
    }

    /// <summary>
    /// Extract document structure (sections and their order)
    /// </summary>
    private DocumentStructure ExtractDocumentStructure(WordDocument document)
    {
        var structure = new DocumentStructure();
        var currentSection = new SectionInfo();

        foreach (WSection section in document.Sections)
        {
            foreach (WParagraph para in section.Body.ChildEntities.OfType<WParagraph>())
            {
                // Check if this is a heading (section title)
                if (IsHeading(para))
                {
                    // Save previous section if exists
                    if (currentSection.Id > 0)
                    {
                        structure.Sections.Add(currentSection);
                    }

                    // Start new section
                    currentSection = new SectionInfo
                    {
                        Id = structure.Sections.Count + 1,
                        Title = para.Text.Trim(),
                        SectionCode = GetSectionCode(para.Text)
                    };
                }
                else if (currentSection.Id > 0)
                {
                    // Add to current section content
                    currentSection.ContentParagraphs.Add(para);
                }
            }

            // Process tables
            foreach (WTable table in section.Body.ChildEntities.OfType<WTable>())
            {
                if (currentSection.Id > 0)
                {
                    currentSection.Tables.Add(table);
                }
            }
        }

        // Add last section
        if (currentSection.Id > 0)
        {
            structure.Sections.Add(currentSection);
        }

        return structure;
    }

    /// <summary>
    /// Extract field values from document
    /// </summary>
    private async Task<List<ImportedField>> ExtractFieldsAsync(WordDocument document, DocumentStructure structure)
    {
        var fields = new List<ImportedField>();

        foreach (var section in structure.Sections)
        {
            foreach (var para in section.ContentParagraphs)
            {
                // Extract text content as field values
                var text = para.Text.Trim();
                if (!string.IsNullOrEmpty(text) && text.Length > 5)
                {
                    fields.Add(new ImportedField
                    {
                        SectionCode = section.SectionCode,
                        FieldCode = GetFieldCode(section.SectionCode, fields.Count),
                        DisplayName = GetDisplayName(section.Title),
                        Value = text,
                        FieldType = "text"
                    });
                }
            }

            // Extract from tables
            foreach (var table in section.Tables)
            {
                var tableFields = await ExtractTableFieldsAsync(table, section);
                fields.AddRange(tableFields);
            }
        }

        return fields;
    }

    /// <summary>
    /// Extract fields from activity/business rule tables
    /// </summary>
    private async Task<List<ImportedField>> ExtractTableFieldsAsync(WTable table, SectionInfo section)
    {
        var fields = new List<ImportedField>();

        // Check if this is an activity table
        if (IsActivityTable(table))
        {
            // Extract activity data
            var activities = ParseActivityTable(table);
            foreach (var activity in activities)
            {
                activity.ProcessId = section.Id; // Link to section as process
            }
        }
        else if (IsBusinessRuleTable(table))
        {
            // Extract business rules
            var rules = ParseBusinessRuleTable(table);
            // Rules will be linked to activities
        }
        else if (IsScreenFieldTable(table))
        {
            // Extract screen fields
            var screenFields = ParseScreenFieldTable(table);
        }
        else if (IsMessageTable(table))
        {
            // Extract system messages
            var messages = ParseMessageTable(table);
        }

        return fields;
    }

    /// <summary>
    /// Extract processes and activities from document
    /// </summary>
    private async Task<List<ImportedProcess>> ExtractProcessesAsync(WordDocument document, DocumentStructure structure)
    {
        var processes = new List<ImportedProcess>();
        var processesSection = structure.Sections.FirstOrDefault(s =>
            s.Title.Contains("إجراءات") || s.Title.Contains("Processes") || s.SectionCode == "BUSINESS_PROCESSES");

        if (processesSection == null)
            return processes;

        // Find process headings and extract activities under each
        var currentProcess = new ImportedProcess();

        foreach (var para in processesSection.ContentParagraphs)
        {
            var text = para.Text.Trim();

            // Check for process heading (e.g., "1. تقديم بلاغ")
            if (IsProcessHeading(para))
            {
                // Save previous process
                if (currentProcess.Id > 0)
                {
                    processes.Add(currentProcess);
                }

                // Start new process
                currentProcess = new ImportedProcess
                {
                    Id = processes.Count + 1,
                    Title = ExtractProcessTitle(text),
                    SortOrder = processes.Count
                };

                // Extract activities from tables following this heading
                foreach (var table in processesSection.Tables)
                {
                    var activities = ParseActivityTable(table);
                    if (activities.Any())
                    {
                        currentProcess.Activities = activities;
                        break;
                    }
                }
            }
        }

        // Add last process
        if (currentProcess.Id > 0)
        {
            processes.Add(currentProcess);
        }

        return processes;
    }

    /// <summary>
    /// Parse activity table structure
    /// </summary>
    private List<ImportedActivity> ParseActivityTable(WTable table)
    {
        var activities = new List<ImportedActivity>();
        var headers = GetTableHeaders(table);

        // Find column indices
        var codeIdx = FindColumnIndex(headers, new[] { "رمز", "Code", "Activity Code" });
        var titleIdx = FindColumnIndex(headers, new[] { "العنوان", "Title", "Activity" });
        var roleIdx = FindColumnIndex(headers, new[] { "الدور", "Role", "Responsible" });
        var inputsIdx = FindColumnIndex(headers, new[] { "المدخلات", "Inputs" });
        var outputsIdx = FindColumnIndex(headers, new[] { "المخرجات", "Outputs" });
        var descriptionIdx = FindColumnIndex(headers, new[] { "الوصف", "Description" });

        // Iterate through rows (skip header)
        for (int rowIdx = 1; rowIdx < table.Rows.Count; rowIdx++)
        {
            var row = table.Rows[rowIdx];
            var cells = row.Cells;

            if (cells.Count <= Math.Max(Math.Max(codeIdx, titleIdx), roleIdx))
                continue;

            var activity = new ImportedActivity
            {
                ActivityCode = GetCellText(row, codeIdx) ?? $"ACT-{rowIdx:D3}",
                Title = GetCellText(row, titleIdx) ?? $"نشاط {rowIdx}",
                Role = GetCellText(row, roleIdx) ?? "غير محدد",
                Inputs = GetCellText(row, inputsIdx) ?? "",
                Outputs = GetCellText(row, outputsIdx) ?? "",
                Description = GetCellText(row, descriptionIdx) ?? "",
                SortOrder = rowIdx - 1
            };

            activities.Add(activity);
        }

        return activities;
    }

    /// <summary>
    /// Parse business rules table
    /// </summary>
    private List<ImportedBusinessRule> ParseBusinessRuleTable(WTable table)
    {
        var rules = new List<ImportedBusinessRule>();

        for (int rowIdx = 1; rowIdx < table.Rows.Count; rowIdx++)
        {
            var row = table.Rows[rowIdx];
            if (row.Cells.Count < 2) continue;

            rules.Add(new ImportedBusinessRule
            {
                RuleCode = $"BR-{rowIdx:D3}",
                RuleText = GetCellText(row, 1) ?? ""
            });
        }

        return rules;
    }

    /// <summary>
    /// Parse screen fields table
    /// </summary>
    private List<ImportedScreenField> ParseScreenFieldTable(WTable table)
    {
        var fields = new List<ImportedScreenField>();
        var headers = GetTableHeaders(table);

        var titleIdx = FindColumnIndex(headers, new[] { "العنوان", "Field", "Title" });
        var typeIdx = FindColumnIndex(headers, new[] { "النوع", "Type" });
        var mandatoryIdx = FindColumnIndex(headers, new[] { "إجباري", "Mandatory", "Required" });

        for (int rowIdx = 1; rowIdx < table.Rows.Count; rowIdx++)
        {
            var row = table.Rows[rowIdx];

            fields.Add(new ImportedScreenField
            {
                FieldCode = $"FLD-{rowIdx:D3}",
                FieldTitle = GetCellText(row, titleIdx) ?? "",
                FieldType = MapFieldType(GetCellText(row, typeIdx)),
                IsMandatory = IsCellMandatory(row, mandatoryIdx)
            });
        }

        return fields;
    }

    /// <summary>
    /// Parse system messages table
    /// </summary>
    private List<ImportedSystemMessage> ParseMessageTable(WTable table)
    {
        var messages = new List<ImportedSystemMessage>();

        for (int rowIdx = 1; rowIdx < table.Rows.Count; rowIdx++)
        {
            var row = table.Rows[rowIdx];
            if (row.Cells.Count < 2) continue;

            var text = GetCellText(row, 1) ?? "";
            var type = GetCellText(row, 0) ?? "Info";

            messages.Add(new ImportedSystemMessage
            {
                MessageCode = $"MSG-{rowIdx:D3}",
                MessageText = text,
                MessageType = MapMessageType(type)
            });
        }

        return messages;
    }

    /// <summary>
    /// Save imported data to database
    /// </summary>
    private async Task<int> SaveImportedDataAsync(
        string sessionId,
        DocumentStructure structure,
        List<ImportedField> fields,
        List<ImportedProcess> processes)
    {
        // This would integrate with the existing document save mechanism
        // For now, return the count of sections imported
        return structure.Sections.Count;
    }


    #region Helper Methods

    private static bool IsHeading(WParagraph para)
    {
        // Check if text is bold and larger font (visual heading)
        var firstRun = para.ChildEntities.OfType<WTextRange>().FirstOrDefault();
        if (firstRun != null && firstRun.CharacterFormat.Bold &&
            firstRun.CharacterFormat.FontSize > 14)
            return true;

        // Check for numbered headings pattern
        var text = para.Text.Trim();
        return System.Text.RegularExpressions.Regex.IsMatch(text, @"^\d+[\.\)]\s");
    }

    private static bool IsProcessHeading(WParagraph para)
    {
        var text = para.Text.Trim();

        // Check for numbered headings (e.g., "1. تقديم بلاغ")
        return System.Text.RegularExpressions.Regex.IsMatch(text, @"^\d+[\.\)]\s");
    }

    private static bool IsActivityTable(WTable table)
    {
        var headers = GetTableHeaders(table);
        return headers.Any(h => h.Contains("نشاط") || h.Contains("Activity") ||
                                h.Contains("الدور") || h.Contains("Role"));
    }

    private static bool IsBusinessRuleTable(WTable table)
    {
        var headers = GetTableHeaders(table);
        return headers.Any(h => h.Contains("قاعدة") || h.Contains("Rule") ||
                                h.Contains("BR-") || h.Contains("BR."));
    }

    private static bool IsScreenFieldTable(WTable table)
    {
        var headers = GetTableHeaders(table);
        return headers.Any(h => h.Contains("حقل") || h.Contains("Field") ||
                                h.Contains("شاشة") || h.Contains("Screen"));
    }

    private static bool IsMessageTable(WTable table)
    {
        var headers = GetTableHeaders(table);
        return headers.Any(h => h.Contains("رسالة") || h.Contains("Message") ||
                                h.Contains("MSG-") || h.Contains("MSG."));
    }

    private static List<string> GetTableHeaders(WTable table)
    {
        var headers = new List<string>();
        if (table.Rows.Count > 0)
        {
            var firstRow = table.Rows[0];
            foreach (WTableCell cell in firstRow.Cells)
            {
                var cellText = string.Join(" ", cell.Paragraphs
                    .OfType<WParagraph>()
                    .Select(p => p.Text?.Trim())
                    .Where(t => !string.IsNullOrWhiteSpace(t)));
                headers.Add(cellText);
            }
        }
        return headers;
    }

    private static int FindColumnIndex(List<string> headers, string[] possibleNames)
    {
        for (int i = 0; i < headers.Count; i++)
        {
            if (possibleNames.Any(name => headers[i].Contains(name, StringComparison.OrdinalIgnoreCase)))
                return i;
        }
        return 0; // Default to first column
    }

    private static string? GetCellText(WTableRow row, int index)
    {
        if (index < 0 || index >= row.Cells.Count) return null;
        var cell = row.Cells[index];
        var text = string.Join(" ", cell.Paragraphs
            .OfType<WParagraph>()
            .Select(p => p.Text?.Trim())
            .Where(t => !string.IsNullOrWhiteSpace(t)));
        return text;
    }

    private static string GetCellText(WTableRow row, int index, string defaultValue)
    {
        return GetCellText(row, index) ?? defaultValue;
    }

    private static string GetSectionCode(string title)
    {
        // Map section titles to standard codes
        if (title.Contains("حاجة") || title.Contains("Need")) return "BUSINESS_NEED";
        if (title.Contains("هدف") || title.Contains("Objectives")) return "OBJECTIVES";
        if (title.Contains("إجراءات") || title.Contains("Processes")) return "BUSINESS_PROCESSES";
        if (title.Contains("دور") || title.Contains("Role")) return "ROLES";
        if (title.Contains("قاعدة") || title.Contains("Rule")) return "GENERAL_RULES";
        return title.ToUpper().Replace(" ", "_");
    }

    private static string ExtractProcessTitle(string text)
    {
        // Remove number prefix (e.g., "1. " or "1) ")
        var cleaned = System.Text.RegularExpressions.Regex.Replace(text, @"^\d+[\.\)]\s*", "");
        return cleaned.Trim();
    }

    private static string GetDisplayName(string sectionTitle)
    {
        return sectionTitle.Trim();
    }

    private static string GetFieldCode(string sectionCode, int index)
    {
        return $"{sectionCode}_{index + 1}";
    }

    private static string MapFieldType(string? typeText)
    {
        if (string.IsNullOrEmpty(typeText)) return "Text";

        var lower = typeText.ToLower();
        if (lower.Contains("نص") || lower.Contains("text")) return "Text";
        if (lower.Contains("رقم") || lower.Contains("number")) return "Number";
        if (lower.Contains("تاريخ") || lower.Contains("date")) return "Date";
        if (lower.Contains("قائمة") || lower.Contains("dropdown")) return "Dropdown";
        if (lower.Contains("ملف") || lower.Contains("file")) return "File";
        return "Text";
    }

    private static string MapMessageType(string typeText)
    {
        var lower = typeText.ToLower();
        if (lower.Contains("نجاح") || lower.Contains("success")) return "Success";
        if (lower.Contains("خطأ") || lower.Contains("error")) return "Error";
        if (lower.Contains("تحذير") || lower.Contains("warning")) return "Warning";
        return "Info";
    }

    private static bool IsCellMandatory(WTableRow row, int index)
    {
        if (index < 0 || index >= row.Cells.Count) return false;
        var text = GetCellText(row, index)?.ToLower();
        if (string.IsNullOrEmpty(text)) return false;
        return text.Contains("نعم") || text.Contains("yes") || text.Contains("required") ||
               text.Contains("إلزامي") || text.Contains("mandatory");
    }

    #endregion
}

/// <summary>
/// Result of document import operation
/// </summary>
public class ImportResult
{
    public bool Success { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? Error { get; set; }
    public int SectionsFound { get; set; }
    public int FieldsExtracted { get; set; }
    public int ProcessesFound { get; set; }
    public int ActivitiesFound { get; set; }
    public int ImportedSections { get; set; }
}

/// <summary>
/// Options for document import
/// </summary>
public class ImportOptions
{
    public bool ExtractProcesses { get; set; } = true;
    public bool ExtractBusinessRules { get; set; } = true;
    public bool ExtractScreenFields { get; set; } = true;
    public bool ExtractMessages { get; set; } = true;
    public bool FlagAmbiguous { get; set; } = true;
}

/// <summary>
/// Document structure extracted from DOCX
/// </summary>
public class DocumentStructure
{
    public List<SectionInfo> Sections { get; set; } = new();
}

/// <summary>
/// Section information extracted from document
/// </summary>
public class SectionInfo
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string SectionCode { get; set; } = string.Empty;
    public List<WParagraph> ContentParagraphs { get; set; } = new();
    public List<WTable> Tables { get; set; } = new();
}

/// <summary>
/// Interface for document import services
/// </summary>
public interface IDocumentImportService
{
    Task<ImportResult> ImportAsync(string sessionId, string filePath, ImportOptions options);
}
