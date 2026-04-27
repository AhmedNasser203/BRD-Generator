namespace DocumentAiGenerator.Models;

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
    public List<string> ContentParagraphs { get; set; } = new();
    public List<TableInfo> Tables { get; set; } = new();
}

/// <summary>
/// Table information extracted from document
/// </summary>
public class TableInfo
{
    public List<string> Headers { get; set; } = new();
    public List<List<string>> Rows { get; set; } = new();
}

/// <summary>
/// Imported field data
/// </summary>
public class ImportedField
{
    public string SectionCode { get; set; } = string.Empty;
    public string FieldCode { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string FieldType { get; set; } = "text";
    public string? Prompt { get; set; }
}

/// <summary>
/// Imported process data
/// </summary>
public class ImportedProcess
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public List<ImportedActivity>? Activities { get; set; }
}

/// <summary>
/// Imported activity data
/// </summary>
public class ImportedActivity
{
    public int ProcessId { get; set; }
    public string ActivityCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Inputs { get; set; } = string.Empty;
    public string Outputs { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public List<ImportedBusinessRule>? BusinessRules { get; set; }
    public List<ImportedScreenField>? ScreenFields { get; set; }
    public List<ImportedSystemMessage>? SystemMessages { get; set; }
}

/// <summary>
/// Imported business rule data
/// </summary>
public class ImportedBusinessRule
{
    public string RuleCode { get; set; } = string.Empty;
    public string RuleText { get; set; } = string.Empty;
}

/// <summary>
/// Imported screen field data
/// </summary>
public class ImportedScreenField
{
    public string FieldCode { get; set; } = string.Empty;
    public string FieldTitle { get; set; } = string.Empty;
    public string FieldType { get; set; } = "Text";
    public bool IsMandatory { get; set; }
    public string? Notes { get; set; }
    public List<string>? LinkedMessageCodes { get; set; }
}

/// <summary>
/// Imported system message data
/// </summary>
public class ImportedSystemMessage
{
    public string MessageCode { get; set; } = string.Empty;
    public string MessageText { get; set; } = string.Empty;
    public string MessageType { get; set; } = "Info";
    public string? Channel { get; set; }
}
