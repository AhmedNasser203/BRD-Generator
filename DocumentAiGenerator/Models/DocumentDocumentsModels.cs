// Models/DocumentModels.cs - Updated Document Models
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace DocumentAiGenerator.Models;

// Document Session Status
public enum ProgressStatus
{
    Started = 0,
    InProgress = 1,
    Completed = 2,
    Cancelled = 3,
    Paused = 4,
    Error = 5
}

public enum DataProcessingTypes {
    Simple=1,
    AI=2,

}

// Field Types

// Section Types
public enum SectionTypes
{
    Primary = 1,
    Secondary = 2,
    Optional = 3
}

// Document Type
public class Template
{
    public int Id { get; set; }

    [Required]
    [StringLength(50)]
    public string Code { get; set; }

    [Required]
    [StringLength(200)]
    public string DisplayName { get; set; }

    [StringLength(500)]
    public string Description { get; set; }

    [StringLength(100)]
    public string Icon { get; set; }

    [StringLength(20)]
    public string Color { get; set; }

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }

    public string? SystemPrompt { get; set; }

    // Navigation properties
    public virtual List<Section> Sections { get; set; } = new();
    public virtual List<Session> Sessions { get; set; } = new();
}

// Document Type DTO
public class TemplateDto
{
    public int Id { get; set; }
    public string Code { get; set; }
    public string DisplayName { get; set; }
    public string Description { get; set; }
    public string Icon { get; set; }
    public string Color { get; set; }
    public int SectionsCount { get; set; }
    public bool IsActive { get; set; }
}

// Document Section
public class Section
{
    public int Id { get; set; }

    public int TemplateId { get; set; }

    [Required]
    [StringLength(50)]
    public string Code { get; set; }

    [Required]
    [StringLength(200)]
    public string DisplayName { get; set; }

    [StringLength(500)]
    public string Description { get; set; }

    public SectionTypes SectionType { get; set; } = SectionTypes.Primary;

    public bool IsRequired { get; set; } = false;

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }

    public string ContentTemplate { get; set; }

    public int DataProcessingTypeId { get; set; }
    public string ProcessingInstructions { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public virtual Template Template { get; set; }
    public virtual List<FieldDto> Fields { get; set; } = new();
}

// Document Section DTO
public class SectionDto
{
    public int Id { get; set; }
    public int TemplateId { get; set; }
    public string Code { get; set; }
    public string DisplayName { get; set; }
    public string Description { get; set; }
    public SectionTypes SectionType { get; set; }
    public bool IsRequired { get; set; }
    public bool IsActive { get; set; }
    public int SortOrder { get; set; }
    public int FieldCount { get; set; }
    public List<FieldDto> Fields { get; set; } = new();
}


// Section Field DTO - Updated
public class FieldDto
{

    public int Id { get { return FieldId; } set { FieldId = value; } }
    public int FieldId { get; set; }
    public int ParentFieldId { get; set; }
    public int SectionId { get; set; }
    public string FieldCode { get; set; }
    public string DisplayName { get; set; }
    public int FieldType { get; set; }
    public bool IsRequired { get; set; } = false;
    public int SortOrder { get; set; } = 0;
    public string Prompt { get; set; }
    public string PlaceholderText { get; set; }
    public string HelpText { get; set; }
    public string DefaultValue { get; set; }

    public string ValidationRules { get; set; } // JSON
    public string FieldOptions { get; set; } // JSON

    public int DataProcessingTypeId { get; set; }
    public string ProcessingInstructions { get; set; }
    public string? EnhancedPrompt { get; set; }
    public string ModelHint { get; set; } = "light";
    public string? ExampleOutput { get; set; }
    public string OutputFormat { get; set; } = "text";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IncludeDynamicFields { get; set; } = false;
    // Navigation properties
    public virtual Section Section { get; set; }
    public int? MinLength { get; set; }
    public int? MaxLength { get; set; }
    public string ContentTemplate { get; set; }
    public bool IsDynamic { get; set; } = false;
    public List<FieldDto> DynamicFields { get; set; } = new List<FieldDto>();
    public bool IsConditional { get; internal set; }
    public string ConditionalLogic { get; internal set; }
    public string CreatedBy { get; internal set; }
    public DateTime? UpdatedAt { get; internal set; }
}

// Enum for Field Types
// Enum for Field Types - Merged
public enum FieldTypes
{
    Text = 1,
    Textarea = 2,
    Number = 3,
    Date = 4,
    Boolean = 5,
    Select = 6,
    List = 7,
    StructuredList = 8,
    MessageStructure = 9,
    TermsStructure = 10,
    FileUpload = 11,
    RichText = 12,
    Email = 13,
    Checkbox = 14,
    Radio = 15,
}

// Document Session
public class Session
{
    [Required]
    [StringLength(100)]
    public string SessionId { get; set; }

    [Required]
    [StringLength(100)]
    public string UserId { get; set; }

    public int TemplateId { get; set; }

    [Required]
    [StringLength(300)]
    public string ProjectName { get; set; }

    public ProgressStatus Status { get; set; } = ProgressStatus.Started;

    public string SelectedSections { get; set; } // JSON array of section IDs

    public string CollectedData { get; set; } // JSON object

    public int TotalSteps { get; set; }

    public int CompletedSteps { get; set; }

    public int? CurrentSectionId { get; set; }

    public int? CurrentFieldId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime LastUpdated { get; set; } = DateTime.UtcNow;

    public DateTime? CompletedAt { get; set; }
    //for dynamic fields
    [StringLength(20)]
    public string CurrentFieldType { get; set; } = "regular";

    /// <summary>wizard | conversation (006)</summary>
    [StringLength(20)]
    public string CreationMode { get; set; } = SessionCreationModes.Wizard;

    /// <summary>Conversational gathering state JSON (006); served through the conversation API, not raw.</summary>
    [JsonIgnore]
    public string? GatheringState { get; set; }

    // Navigation properties
    public virtual Template Template { get; set; }
    public virtual List<GeneratedDocument> GeneratedDocuments { get; set; } = new();

    // Additional properties for display
    [JsonIgnore]
    public string TemplateName { get; set; }

    [JsonIgnore]
    public string TemplateDescription { get; set; }
}

// Session Progress DTO
public class SessionProgressDto
{
    public string SessionId { get; set; }
    public string ProjectName { get; set; }
    public ProgressStatus Status { get; set; }
    public int CompletedSteps { get; set; }
    public int TotalSteps { get; set; }
    public decimal ProgressPercentage { get; set; }
    public SectionDto CurrentSection { get; set; }
    public FieldDto CurrentField { get; set; }

    public DynamicFieldsProgress DynamicFieldsProgress { get; set; }

    public int TotalDynamicFields { get; set; }
    public int CompletedDynamicFields { get; set; }

    public Dictionary<string, object> CollectedData { get; set; } = new();

    // Additional properties for dynamic fields
    public List<DynamicFieldsProgress> DynamicFieldsGroups { get; set; } = new List<DynamicFieldsProgress>();
    public bool HasDynamicFields => DynamicFieldsGroups.Any();
    public int TotalDynamicFieldsInSession => DynamicFieldsGroups.Sum(g => g.TotalDynamicFields);
    public int CompletedDynamicFieldsInSession => DynamicFieldsGroups.Sum(g => g.CompletedDynamicFields);
}


// Generated Document
public class GeneratedDocument
{
    public Guid Id { get; set; }

    public String SessionId { get; set; }

    public string Title { get; set; }

    public string Content { get; set; }

    public string Format { get; set; } = "markdown";

    public long FileSize { get; set; }

    public string SectionMapping { get; set; } // JSON

    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;

    public bool IsActive { get; set; } = true;

}

// Document Generation Result
public class DocumentGenerationResult
{
    public Guid DocumentId { get; set; }
    public string Content { get; set; }
    public string Format { get; set; }
    public DateTime GeneratedAt { get; set; }
    public string DownloadUrl { get; set; }
    public long FileSize { get; set; }
    public Dictionary<string, object> Metadata { get; set; } = new();
}

// Bookmark
public class Bookmark
{
    public int Id { get; set; }

    [Required]
    [StringLength(100)]
    public string UserId { get; set; }

    [Required]
    [StringLength(100)]
    public string SessionId { get; set; }

    [Required]
    [StringLength(200)]
    public string Title { get; set; }

    [StringLength(500)]
    public string Description { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Additional properties
    [JsonIgnore]
    public string BookmarkType { get; set; }
}

// Request Models
public class StartSessionRequest
{
    [Required]
    public int TemplateId { get; set; }

    [Required]
    public List<int> SelectedSectionIds { get; set; } = new();

    [Required]
    [StringLength(300)]
    public string ProjectName { get; set; }
}

public class ProcessFieldRequest
{
    [Required]
    public string SessionId { get; set; }

    [Required]
    public int FieldId { get; set; }

    public object FieldValue { get; set; }
    public bool IsInDynamicFieldsMode { get;  set; }
}

public class    GenerateDocumentRequest
{
    [Required]
    public string SessionId { get; set; }

    [StringLength(20)]
    public string Format { get; set; } = "markdown";

    /// <summary>When true, skip the auto-quality-review before generation (T061).</summary>
    public bool SkipReview { get; set; } = false;
}

// N8N Response Models
public class N8nResponse
{
    public bool Success { get; set; } = true;
    public string Output { get; set; } = "";
    public string Error { get; set; } = "";
    public Dictionary<string, object> Metadata { get; set; } = new();
}

// Employee Data for N8N
public class EmployeeData
{
    public string EmployeeId { get; set; }
    public string ArabicName { get; set; }
    public string EnglishName { get; set; }
    public string NickName { get; set; }
    public string SessionId { get; set; }
}

// Settings Models
public class N8nSettings
{
    // ── Version switching ─────────────────────────────────────────────────────
    // Set UseOpenRouterAgents=true in appsettings to switch ALL UC agents
    // and the document generator to the OpenRouter versions — no code changes needed.
    public bool UseOpenRouterAgents { get; set; } = false;
    public string LocalBaseUrl { get; set; } = "http://localhost:5678";
    public string OpenRouterBaseUrl { get; set; } = "http://localhost:5679";

    // Resolved at call time based on UseOpenRouterAgents flag
    public string ActiveBaseUrl => UseOpenRouterAgents ? OpenRouterBaseUrl : LocalBaseUrl;

    // Kept for backward-compatibility with existing code that reads BaseUrl directly
    public string BaseUrl { get; set; } = "http://localhost:5678";

    // ── Document AI Generator endpoints ───────────────────────────────────────
    public string DocumentFieldProcessorEndpoint { get; set; } = "webhook/document-field-processor";
    public string DocumentCompleteGeneratorEndpoint { get; set; } = "webhook/document-complete-generator";
    public string DocumentReviewEndpoint { get; set; } = "webhook/document-review";
    public string FieldSuggestionsEndpoint { get; set; } = "webhook/field-suggestions";
    public string FlowDiagramEndpoint { get; set; } = "webhook/flow-diagram-generator";
    public string QualityAuditEndpoint { get; set; } = "webhook/quality-audit";

    // ── Use Case AI Agent endpoints ───────────────────────────────────────────
    // Both local and OpenRouter versions use identical webhook paths —
    // switching is done by changing ActiveBaseUrl, not the endpoint name.
    public string UcMainDataEndpoint { get; set; } = "webhook/uc-main-data";
    public string UcBusinessRulesEndpoint { get; set; } = "webhook/uc-business-rules";
    public string UcScreenFieldsEndpoint { get; set; } = "webhook/uc-screen-fields";
    public string UcSystemMessagesEndpoint { get; set; } = "webhook/uc-system-messages";

    // ── Retry / timeout ───────────────────────────────────────────────────────
    public string ApiKey { get; set; } = "";
    public int TimeoutMinutes { get; set; } = 10;
    public int ReviewTimeoutMinutes { get; set; } = 5;
    public int SuggestionTimeoutSeconds { get; set; } = 30;
    public bool EnableRetry { get; set; } = true;
    public int MaxRetryAttempts { get; set; } = 3;
    public int RetryDelaySeconds { get; set; } = 5;
}

// Validation Models
public class ValidationException : Exception
{
    public ValidationException(string message) : base(message) { }
    public ValidationException(string message, Exception innerException) : base(message, innerException) { }
}

public class ValidationResult
{
    public bool IsValid { get; set; } = true;
    public string ErrorMessage { get; set; } = "";
    public List<string> ValidationErrors { get; set; } = new();
}

public class N8nDocumentFieldRequest
{
    public string SessionId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string FieldValue { get; set; } = string.Empty;
    public string Prompt { get; set; } = string.Empty;
    public int DataProcessingTypeId { get; set; }
    // Context-aware AI fields (US1)
    public List<ContextField> PreviousFields { get; set; } = new();
    public string DocumentType { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;

    /// <summary>
    /// Hint for n8n to select the appropriate AI model.
    /// "heavy" = GPT-4o / Claude Opus (complex structured fields, tables, procedures)
    /// "light" = GPT-4o-mini / Claude Haiku (simple text, short lists)
    /// </summary>
    public string ModelHint { get; set; } = "light";

    /// <summary>Field type id (1=Text,2=Textarea,7=List,8=StructuredList,9=MessageStructure,10=TermsStructure)</summary>
    public int FieldType { get; set; } = 1;

    /// <summary>Column names for structured field types (FieldType 8/9/10)</summary>
    public List<string> Columns { get; set; } = new();
}

public class N8nCompleteDocumentRequest
{
    public string SessionId { get; set; }
    public string ProjectName { get; set; }
    public int TemplateId { get; set; }
    public List<int> SelectedSections { get; set; }
    public Dictionary<string, object> CollectedData { get; set; }
    public string OutputFormat { get; set; }
    public DocumentGenerationSettings GenerationSettings { get; set; }
    public EmployeeData EmployeeData { get; set; }
    public DateTime RequestTime { get; set; }
}

public class N8nContentEnhancementRequest
{
    public string SessionId { get; set; }
    public string OriginalContent { get; set; }
    public string EnhancementType { get; set; }
    public string TargetLanguage { get; set; }
    public EmployeeData EmployeeData { get; set; }
    public DateTime RequestTime { get; set; }
}

public class N8nFieldSuggestionRequest
{
    public string SessionId { get; set; }
    public string FieldCode { get; set; }
    public string FieldName { get; set; }
    public string FieldType { get; set; }
    public string FieldPrompt { get; set; }
    public Dictionary<string, object> CollectedData { get; set; }
    public EmployeeData EmployeeData { get; set; }
    public DateTime RequestTime { get; set; }
}

public class DocumentGenerationSettings
{
    public bool IncludeTableOfContents { get; set; }
    public bool IncludeHeaderFooter { get; set; }
    public bool IncludeMetadata { get; set; }
    public string Language { get; set; }
    public string Style { get; set; }
}

public class N8nHealthStatus
{
    public bool IsHealthy { get; set; }
    public string Message { get; set; }
    public DateTime? LastCheck { get; set; }
    public Dictionary<string, object> Details { get; set; }
}

public class GeneratedDocumentFieldDto
{
    public int GeneratedFieldId { get; set; }
    public int FieldId { get; set; }
    public string SessionId { get; set; }
    public string FieldCode { get; set; } = string.Empty;
    public string FieldValue { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Prompt { get; set; } = string.Empty;
    public string ContentTemplate { get; set; } = string.Empty;
    public int DataProcessingTypeId { get; set; }
    public Guid GeneratedDocumentsId { get; set; }
    public int TemplateId { get; set; }
    public string? AiEnhancedValue { get; set; }
    public string? SectionName { get; set; }
    public string? SectionCode { get; set; }
    // Added for wizard: AI processing status and section FK
    public int AiProcessingStatus { get; set; }
    public int? SectionId { get; set; }
    public int FieldType { get; set; } = 1;
    public List<string> Columns { get; set; } = new();
    /// <summary>Raw JSON from Fields.FieldOptions — set by repository, not serialised to API</summary>
    [JsonIgnore]
    public string? FieldOptions { get; set; }
    public string? AiContradictions { get; set; }
    public string? AiSuggestions { get; set; }
    /// <summary>agent | ba_edited | null (006)</summary>
    public string? ValueSource { get; set; }
}

// ── Context-aware AI (US1) ─────────────────────────────────────────────────

public class ContextField
{
    public string SectionName { get; set; } = string.Empty;
    public string FieldDisplayName { get; set; } = string.Empty;
    public string FieldValue { get; set; } = string.Empty;
    public string AiEnhancedValue { get; set; } = string.Empty;
    public bool IsSameSection { get; set; }
}

public class N8nFieldProcessingResult
{
    public bool Success { get; set; }
    public string FieldCode { get; set; } = string.Empty;
    public string OriginalValue { get; set; } = string.Empty;
    public string EnhancedValue { get; set; } = string.Empty;
    public List<ContradictionDto> Contradictions { get; set; } = new();
    public List<string> Suggestions { get; set; } = new();
    public int ProcessingTimeMs { get; set; }
    public string? ErrorMessage { get; set; }
}

// ── Versioning (US4) ──────────────────────────────────────────────────────

public class DocumentVersionDto
{
    public int Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public int VersionNumber { get; set; }
    public Guid GeneratedDocumentId { get; set; }
    public string FieldSnapshot { get; set; } = string.Empty;
    public string? ChangeSummary { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedByUserId { get; set; } = string.Empty;
}

public class VersionDiffDto
{
    public int FromVersion { get; set; }
    public int ToVersion { get; set; }
    public List<FieldChangeDto> Changes { get; set; } = new();
    public int TotalChanges => Changes.Count;
}

public class FieldChangeDto
{
    public string FieldCode { get; set; } = string.Empty;
    public string FieldDisplayName { get; set; } = string.Empty;
    public string SectionName { get; set; } = string.Empty;
    public string OldValue { get; set; } = string.Empty;
    public string NewValue { get; set; } = string.Empty;
    public string ChangeType { get; set; } = "modified"; // added, removed, modified
}

// ── Quality Scoring (US5) ─────────────────────────────────────────────────

public class QualityScoreDto
{
    public int Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public int VersionNumber { get; set; }
    public decimal OverallScore { get; set; }
    public decimal CompletenessScore { get; set; }
    public decimal ConsistencyScore { get; set; }
    public decimal ClarityScore { get; set; }
    public decimal BestPracticeScore { get; set; }
    public List<ContradictionDto> Contradictions { get; set; } = new();
    public List<GapDto> Gaps { get; set; } = new();
    public List<RecommendationDto> Recommendations { get; set; } = new();
    public DateTime ReviewedAt { get; set; }
}

public class QualityScoreDetailDto : QualityScoreDto
{
    public string SessionProjectName { get; set; } = string.Empty;
}

public class ContradictionDto
{
    public string ConflictingField { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Severity { get; set; } = "medium"; // low, medium, high
}

public class GapDto
{
    public string Section { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string SuggestedContent { get; set; } = string.Empty;
}

public class RecommendationDto
{
    public string Category { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string TargetField { get; set; } = string.Empty;
    public string Priority { get; set; } = "medium"; // low, medium, high
}

// ── Wizard Document Builder (002) ─────────────────────────────────────────

public class WizardSectionDto
{
    public int SectionId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public string Status { get; set; } = "not_started"; // not_started | in_progress | complete
    public int FieldCount { get; set; }
    public int CompletedFieldCount { get; set; }
    public int AiProcessedFieldCount { get; set; }
}

public class WizardStateDto
{
    public int CurrentSectionIndex { get; set; }
    public string ActiveTab { get; set; } = "input"; // input | preview
    public List<WizardSectionDto> Sections { get; set; } = new();
}

public class SubmitSectionRequest
{
    [Required]
    public string SessionId { get; set; } = string.Empty;

    [Required]
    public int SectionId { get; set; }

    [Required]
    public Dictionary<int, object> FieldValues { get; set; } = new();
}

public class UpdateFieldRequest
{
    [Required]
    public string SessionId { get; set; } = string.Empty;

    [Required]
    public int FieldId { get; set; }

    public object? NewValue { get; set; }
}

public class FieldWithValueDto : FieldDto
{
    public object? CurrentValue { get; set; }
    public string? AiEnhancedValue { get; set; }
    public int AiProcessingStatus { get; set; } // 0=pending,1=processing,2=complete,3=failed
    public int GeneratedFieldId { get; set; }
    public string? AiContradictions { get; set; }
    public string? AiSuggestions { get; set; }
}

public class SectionFieldsDto
{
    public int SectionId { get; set; }
    public string SectionName { get; set; } = string.Empty;
    public string SectionCode { get; set; } = string.Empty;
    public string Status { get; set; } = "not_started";
    public List<FieldWithValueDto> Fields { get; set; } = new();
}

public class ReviewSectionDto
{
    public int SectionId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string Status { get; set; } = "not_started";
    public int FieldCount { get; set; }
    public int AiProcessedCount { get; set; }
}

public class ReviewSummaryDto
{
    public string SessionId { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public int TotalSections { get; set; }
    public int CompleteSections { get; set; }
    public int TotalFields { get; set; }
    public int AiProcessedFields { get; set; }
    public int AiPendingFields { get; set; }
    public int AiFailedFields { get; set; }
    public int WordCount { get; set; }
    public bool IsReadyToFinalize { get; set; }
    public List<ReviewSectionDto> Sections { get; set; } = new();
}

public class PreviewDocumentDto
{
    public string SessionId { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public int TotalFields { get; set; }
    public int ProcessedFields { get; set; }
    public List<int> PendingFieldIds { get; set; } = new();
}

// Notification events for background AI processing
public class FieldProcessingCompleteDto
{
    public string SessionId { get; set; } = string.Empty;
    public int FieldId { get; set; }
    public int SectionId { get; set; }
    public string EnhancedValue { get; set; } = string.Empty;
    public int ProcessingTimeMs { get; set; }
}

public class FieldProcessingFailedDto
{
    public string SessionId { get; set; } = string.Empty;
    public int FieldId { get; set; }
    public int SectionId { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
}

public class SectionAiCompleteDto
{
    public string SessionId { get; set; } = string.Empty;
    public int SectionId { get; set; }
    public int ProcessedCount { get; set; }
    public int FailedCount { get; set; }
}

// ── Dynamic Fields Models ────────────────────────────────────────

public class DynamicFieldsProgress
{
    public int ParentFieldId { get; set; }
    public string ParentFieldName { get; set; } = string.Empty;
    public int TotalDynamicFields { get; set; }
    public int CompletedDynamicFields { get; set; }
    public int PendingDynamicFields { get; set; }
    public bool IsComplete => CompletedDynamicFields >= TotalDynamicFields;
}

public class DynamicFieldsStatistics
{
    public int TotalDynamicFields { get; set; }
    public int CompletedDynamicFields { get; set; }
    public int PendingDynamicFields { get; set; }
    public int ParentFieldsWithDynamicFields { get; set; }
    public decimal AverageFieldsPerParent { get; set; }
    public DateTime LastCreated { get; set; }
    public DateTime LastUpdated { get; set; }
}

public class DynamicFieldWithParentInfo : FieldDto
{
    public int ParentSectionId { get; set; }
    public string ParentFieldCode { get; set; } = string.Empty;
    public string ParentDisplayName { get; set; } = string.Empty;
    public DateTime? UpdatedAt { get; set; }
}

public class CreateDynamicFieldsRequest
{
    public int ParentFieldId { get; set; }
    public string FieldValue { get; set; } = string.Empty;
    public string Separator { get; set; } = "\n";
    public bool RemoveEmptyLines { get; set; } = true;
    public bool TrimLines { get; set; } = true;
}

public class CreateDynamicFieldsResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public int CreatedFieldsCount { get; set; }
    public List<int> CreatedFieldIds { get; set; } = new();
    public List<string> Errors { get; set; } = new();
}