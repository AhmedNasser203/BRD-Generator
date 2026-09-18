using System.Text.Json.Serialization;

namespace DocumentAiGenerator.Models;

// ─────────────────────────────────────────────────────────────────────────────
// Use Case entity models (replaces DocumentProcess + ProcessActivity hierarchy)
// UseCases are flat under a Session — they belong to the "USE_CASES" wizard section
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Represents a single Use Case stored in the UseCases table
/// </summary>
public class UseCase
{
    public int Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string UcCode { get; set; } = string.Empty;   // UC-001, UC-002 …
    public string Title { get; set; } = string.Empty;
    /// <summary>screen | action-only | integration</summary>
    public string UcType { get; set; } = "screen";
    public string? Role { get; set; }
    public string? Description { get; set; }
    public string? Inputs { get; set; }
    public string? Outputs { get; set; }
    public string? IntegrationPoints { get; set; }
    public string? ReportingRequirements { get; set; }
    public string? Notes { get; set; }
    public string? AiEnhancedData { get; set; }
    public int SortOrder { get; set; } = 0;
    public string Status { get; set; } = "Draft";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    [JsonIgnore]
    public virtual ICollection<UcBusinessRule> BusinessRules { get; set; } = new List<UcBusinessRule>();
    [JsonIgnore]
    public virtual ICollection<UcScreenField> ScreenFields { get; set; } = new List<UcScreenField>();
    [JsonIgnore]
    public virtual ICollection<UcSystemMessage> SystemMessages { get; set; } = new List<UcSystemMessage>();
}

/// <summary>Summary DTO for listing use cases (without child collections)</summary>
public class UseCaseSummaryDto
{
    public int Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string UcCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string UcType { get; set; } = "screen";
    public string? Role { get; set; }
    public int SortOrder { get; set; }
    public string Status { get; set; } = "Draft";
    public int BusinessRulesCount { get; set; }
    public int ScreenFieldsCount { get; set; }
    public int SystemMessagesCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Full detail DTO including all 4-tab child collections</summary>
public class UseCaseDetailDto
{
    public int Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string UcCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string UcType { get; set; } = "screen";
    public string? Role { get; set; }
    public string? Description { get; set; }
    public string? Inputs { get; set; }
    public string? Outputs { get; set; }
    public string? IntegrationPoints { get; set; }
    public string? ReportingRequirements { get; set; }
    public string? Notes { get; set; }
    public string? AiEnhancedData { get; set; }
    public int SortOrder { get; set; }
    public string Status { get; set; } = "Draft";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    // 4 tabs
    public List<UcBusinessRuleDto> BusinessRules { get; set; } = new();
    public List<UcScreenFieldDto> ScreenFields { get; set; } = new();
    public List<UcSystemMessageDto> SystemMessages { get; set; } = new();
}

// ─────────────────────────────────────────────────────────────────────────────
// Request models
// ─────────────────────────────────────────────────────────────────────────────

public class CreateUseCaseRequest
{
    public string? Title { get; set; }
    public string UcType { get; set; } = "screen";
    public string? Role { get; set; }
}

public class UpdateUseCaseMainDataRequest
{
    public string? Title { get; set; }
    public string? UcType { get; set; }
    public string? Role { get; set; }
    public string? Description { get; set; }
    public string? Inputs { get; set; }
    public string? Outputs { get; set; }
    public string? IntegrationPoints { get; set; }
    public string? ReportingRequirements { get; set; }
    public string? Notes { get; set; }
    public string? Status { get; set; }
}

public class ReorderUseCasesRequest
{
    public List<int> UseCaseIds { get; set; } = new();
}

// ─────────────────────────────────────────────────────────────────────────────
// Business Rules models (Tab 2)
// ─────────────────────────────────────────────────────────────────────────────

public class UcBusinessRule
{
    public int Id { get; set; }
    public int UseCaseId { get; set; }
    public string RuleCode { get; set; } = string.Empty;   // BR-001
    /// <summary>validation | access | completion | exception | timing</summary>
    public string? Category { get; set; }
    public string RuleText { get; set; } = string.Empty;
    public int SortOrder { get; set; } = 0;
}

public class UcBusinessRuleDto
{
    public int Id { get; set; }
    public int UseCaseId { get; set; }
    public string RuleCode { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string RuleText { get; set; } = string.Empty;
    public int SortOrder { get; set; }
}

public class UpdateUcBusinessRulesRequest
{
    public List<UcBusinessRuleInputDto> Rules { get; set; } = new();
}

public class UcBusinessRuleInputDto
{
    public string? RuleCode { get; set; }
    /// <summary>validation | access | completion | exception | timing</summary>
    public string? Category { get; set; }
    public string RuleText { get; set; } = string.Empty;
}

// ─────────────────────────────────────────────────────────────────────────────
// Screen Fields models (Tab 3)
// ─────────────────────────────────────────────────────────────────────────────

public class UcScreenField
{
    public int Id { get; set; }
    public int UseCaseId { get; set; }
    public string FieldCode { get; set; } = string.Empty;   // FLD-001
    public string FieldTitle { get; set; } = string.Empty;
    /// <summary>Text|Number|Date|Dropdown|File|Button|Checkbox|RadioButton|TextArea|Label</summary>
    public string FieldType { get; set; } = "Text";
    public bool IsMandatory { get; set; } = false;
    /// <summary>Default | Conditional | N/A</summary>
    public string MandatoryType { get; set; } = "N/A";
    public string? Notes { get; set; }
    /// <summary>Comma-separated MSG codes</summary>
    public string? LinkedMessageCodes { get; set; }
    public int SortOrder { get; set; } = 0;
}

public class UcScreenFieldDto
{
    public int Id { get; set; }
    public int UseCaseId { get; set; }
    public string FieldCode { get; set; } = string.Empty;
    public string FieldTitle { get; set; } = string.Empty;
    public string FieldType { get; set; } = "Text";
    public bool IsMandatory { get; set; }
    public string MandatoryType { get; set; } = "N/A";
    public string? Notes { get; set; }
    public List<string> LinkedMessageCodes { get; set; } = new();
    public int SortOrder { get; set; }
}

public class UpdateUcScreenFieldsRequest
{
    public List<UcScreenFieldInputDto> Fields { get; set; } = new();
}

public class UcScreenFieldInputDto
{
    public string? FieldCode { get; set; }
    public string FieldTitle { get; set; } = string.Empty;
    public string FieldType { get; set; } = "Text";
    public bool IsMandatory { get; set; } = false;
    public string MandatoryType { get; set; } = "N/A";
    public string? Notes { get; set; }
    public List<string>? LinkedMessageCodes { get; set; }
}

// ─────────────────────────────────────────────────────────────────────────────
// System Messages models (Tab 4)
// ─────────────────────────────────────────────────────────────────────────────

public class UcSystemMessage
{
    public int Id { get; set; }
    public int UseCaseId { get; set; }
    public string MessageCode { get; set; } = string.Empty;  // MSG-001
    public string TextAr { get; set; } = string.Empty;
    public string? TextEn { get; set; }
    /// <summary>Success | Error | Warning | Info</summary>
    public string MessageType { get; set; } = "Info";
    /// <summary>Screen | Email | SMS</summary>
    public string Channel { get; set; } = "Screen";
    /// <summary>Comma-separated FLD codes</summary>
    public string? LinkedFieldCodes { get; set; }
    public int SortOrder { get; set; } = 0;
}

public class UcSystemMessageDto
{
    public int Id { get; set; }
    public int UseCaseId { get; set; }
    public string MessageCode { get; set; } = string.Empty;
    public string TextAr { get; set; } = string.Empty;
    public string? TextEn { get; set; }
    public string MessageType { get; set; } = "Info";
    public string Channel { get; set; } = "Screen";
    public List<string> LinkedFieldCodes { get; set; } = new();
    public int SortOrder { get; set; }
}

public class UpdateUcSystemMessagesRequest
{
    public List<UcSystemMessageInputDto> Messages { get; set; } = new();
}

public class UcSystemMessageInputDto
{
    public string? MessageCode { get; set; }
    public string TextAr { get; set; } = string.Empty;
    public string? TextEn { get; set; }
    public string MessageType { get; set; } = "Info";
    public string Channel { get; set; } = "Screen";
    public List<string>? LinkedFieldCodes { get; set; }
}

// ─────────────────────────────────────────────────────────────────────────────
// UC AI Agent request/response models (n8n webhook payloads)
// ─────────────────────────────────────────────────────────────────────────────

// The agents answer with their own key names (code/text/title/type/linkedMessages/linkedFields).
// These mirror that shape so the values are not silently lost against the editor DTOs, whose names
// the wizard's own save path keeps using. Binding is case-insensitive, so no attributes are needed.

public class UcBusinessRuleAgentDto
{
    public string? Code { get; set; }
    public string? Category { get; set; }
    public string? Text { get; set; }
}

public class UcScreenFieldAgentDto
{
    public string? Code { get; set; }
    public string? Title { get; set; }
    public string? Type { get; set; }
    public bool IsMandatory { get; set; }
    public string? MandatoryType { get; set; }
    public string? Notes { get; set; }
    public List<string>? LinkedMessages { get; set; }
}

public class UcSystemMessageAgentDto
{
    public string? Code { get; set; }
    public string? Text { get; set; }
    public string? Type { get; set; }
    public string? Channel { get; set; }
    public List<string>? LinkedFields { get; set; }
}

/// <summary>Payload for Agent 1 — UC Main Data</summary>
public class UcMainDataAgentRequest
{
    public string SystemName { get; set; } = string.Empty;
    public string UcTitle { get; set; } = string.Empty;
    public string? UcDescription { get; set; }
    public string? UcRole { get; set; }
    // Empty string → agent auto-detects type from title + description (matches tester behaviour)
    public string? UcType { get; set; }
    public string? UcInputs { get; set; }
    public string? UcOutputs { get; set; }
    public string? UcIntegrationPoints { get; set; }
    public string? UcReporting { get; set; }
    public string? UcNotes { get; set; }
}

/// <summary>Payload for Agent 2 — UC Business Rules</summary>
public class UcBusinessRulesAgentRequest
{
    public string SystemName { get; set; } = string.Empty;
    public string UcTitle { get; set; } = string.Empty;
    public string? UcType { get; set; }
    public string? UcRole { get; set; }
    public string? UcDescription { get; set; }
    /// <summary>Enriched main data from Agent 1 (optional)</summary>
    public object? MainData { get; set; }
    /// <summary>User-provided seed rules (optional)</summary>
    public string? UcRules { get; set; }
    /// <summary>Screen fields from Agent 3 (for cross-reference, optional)</summary>
    public List<object>? ScreenFields { get; set; }
}

/// <summary>Payload for Agent 3 — UC Screen Fields</summary>
public class UcScreenFieldsAgentRequest
{
    public string SystemName { get; set; } = string.Empty;
    public string UcTitle { get; set; } = string.Empty;
    public string? UcType { get; set; }
    public string? UcRole { get; set; }
    public string? UcDescription { get; set; }
    /// <summary>Enriched main data from Agent 1 (optional)</summary>
    public object? MainData { get; set; }
    /// <summary>Business rules from Agent 2 (optional)</summary>
    public List<object>? BusinessRules { get; set; }
}

/// <summary>Payload for Agent 4 — UC System Messages</summary>
public class UcSystemMessagesAgentRequest
{
    public string SystemName { get; set; } = string.Empty;
    public string UcTitle { get; set; } = string.Empty;
    public string? UcType { get; set; }
    public string? UcRole { get; set; }
    /// <summary>Enriched main data from Agent 1 (optional)</summary>
    public object? MainData { get; set; }
    /// <summary>Screen fields from Agent 3 (for bidirectional linking)</summary>
    public List<object>? ScreenFields { get; set; }
    /// <summary>Business rules from Agent 2 (exception rules drive error messages)</summary>
    public List<object>? BusinessRules { get; set; }
}

/// <summary>Generic UC agent response envelope</summary>
public class UcAgentResponse
{
    public bool Success { get; set; }
    public object? Data { get; set; }
    public string? Error { get; set; }
}
