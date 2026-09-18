using System.Text.Json;
using System.Text.Json.Serialization;

namespace DocumentAiGenerator.Models;

// ── 006 Conversational BRS builder: vocabulary ──────────────────────────────────

/// <summary>
/// Bound to the "ConversationAgent" section. Relative endpoints use N8nSettings.ActiveBaseUrl; absolute URLs pin a
/// specific n8n instance (e.g. the OpenRouter one on :5679 without switching the UC agents to their older versions).
/// </summary>
public class ConversationAgentSettings
{
    public string ConversationEndpoint { get; set; } = "webhook/brs-conversation";
    public string SectionBuilderEndpoint { get; set; } = "webhook/brs-section-builder";
    public int ConversationTimeoutSeconds { get; set; } = 90;
    public int SectionBuilderTimeoutSeconds { get; set; } = 240;
    /// <summary>Recent messages sent with each chat turn; older context lives in the gathered facts.</summary>
    public int HistoryMessages { get; set; } = 12;
    /// <summary>Gathering messages about a section sent to the builder.</summary>
    public int BuilderHistoryMessages { get; set; } = 20;
}

public static class SessionCreationModes
{
    public const string Wizard = "wizard";
    public const string Conversation = "conversation";
}

public static class ConversationScopes
{
    public const string Gathering = "gathering";
    public const string Section = "section";
}

public static class ConversationRoles
{
    public const string User = "user";
    public const string Assistant = "assistant";
}

public static class ConversationModes
{
    public const string Kickoff = "kickoff";
    public const string Gathering = "gathering";
    public const string SectionChat = "section_chat";
}

public static class GatheringStatuses
{
    public const string NotStarted = "not_started";
    public const string Gathering = "gathering";
    public const string Ready = "ready";
    public const string Building = "building";
    public const string Built = "built";
}

/// <summary>GeneratedFields.ValueSource. Same values as the agent-platform migration on the shared database.</summary>
public static class FieldValueSources
{
    public const string Agent = "agent";
    public const string User = "ba_edited";
}

public static class ConversationActions
{
    /// <summary>After the BA approves a build: the agent moves on to the next section, no visible user message.</summary>
    public const string ContinueAfterBuild = "continue_after_build";
}

public static class ConversationJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T? Deserialize<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static JsonElement? ReadElement(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

// ── Persisted state (Sessions.GatheringState, ConversationMessages) ─────────────

public class GatheringStateDto
{
    public string? CurrentSectionCode { get; set; }
    /// <summary>Keyed by upper-case section code.</summary>
    public Dictionary<string, SectionGatheringDto> Sections { get; set; } = new();
}

public class SectionGatheringDto
{
    public string Status { get; set; } = GatheringStatuses.NotStarted;
    public int Readiness { get; set; }
    public List<GatheredFactDto> Facts { get; set; } = new();
    public List<string> Missing { get; set; } = new();
    public DateTime? BuildStartedAt { get; set; }
    public DateTime? BuiltAt { get; set; }
}

public class GatheredFactDto
{
    public string Text { get; set; } = string.Empty;
    public List<string> FieldCodes { get; set; } = new();
}

public class ConversationSessionRow
{
    public string SessionId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public int TemplateId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public string CreationMode { get; set; } = SessionCreationModes.Wizard;
    public string? GatheringState { get; set; }
}

public class ConversationMessageDto
{
    public long Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string Scope { get; set; } = ConversationScopes.Gathering;
    public string? SectionCode { get; set; }
    public string Role { get; set; } = ConversationRoles.User;
    public string Content { get; set; } = string.Empty;
    [JsonIgnore] public string? PayloadJson { get; set; }
    public JsonElement? Payload => ConversationJson.ReadElement(PayloadJson);
    public int? LatencyMs { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Stored in ConversationMessages.PayloadJson for assistant messages.</summary>
public class AssistantMessagePayload
{
    /// <summary>reply | build_notice | build_result</summary>
    public string Kind { get; set; } = "reply";
    public string Mode { get; set; } = ConversationModes.Gathering;
    public AgentQuestion? Question { get; set; }
    public AgentReadyToBuild? ReadyToBuild { get; set; }
    public List<AgentFieldProposal> FieldProposals { get; set; } = new();
    public List<string> OpenPoints { get; set; } = new();
}

// ── Browser API ─────────────────────────────────────────────────────────────────

public class ConversationTurnRequest
{
    public string Scope { get; set; } = ConversationScopes.Gathering;
    public string? SectionCode { get; set; }
    public string? Message { get; set; }
    /// <summary>Optional <see cref="ConversationActions"/> value; replaces the user message.</summary>
    public string? Action { get; set; }
}

public class GatheringSectionView
{
    public int SectionId { get; set; }
    public int Index { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = GatheringStatuses.NotStarted;
    public string WizardStatus { get; set; } = "not_started";
    public int Readiness { get; set; }
    public int FactCount { get; set; }
    public List<string> Missing { get; set; } = new();
}

public class ConversationStateResponse
{
    public string SessionId { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string CreationMode { get; set; } = SessionCreationModes.Conversation;
    public string? CurrentSectionCode { get; set; }
    public List<GatheringSectionView> Sections { get; set; } = new();
    public List<ConversationMessageDto> Messages { get; set; } = new();
}

public class ConversationTurnResponse
{
    public ConversationMessageDto? UserMessage { get; set; }
    public ConversationMessageDto AssistantMessage { get; set; } = new();
    public string? CurrentSectionCode { get; set; }
    public List<GatheringSectionView> Sections { get; set; } = new();
}

// ── n8n contracts: webhook/brs-conversation ─────────────────────────────────────

public class N8nConversationRequest
{
    public string Mode { get; set; } = ConversationModes.Gathering;
    public string SessionId { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string BaName { get; set; } = string.Empty;
    public string DocumentType { get; set; } = "وثيقة متطلبات الأعمال (BRS)";
    public string? CurrentSectionCode { get; set; }
    /// <summary>Lets the agent turn relative dates («بعد 10 أيام») into real ones.</summary>
    public string Today { get; set; } = DateTime.Now.ToString("dd/MM/yyyy");
    public List<N8nSectionContext> Sections { get; set; } = new();
    public List<N8nHistoryMessage> History { get; set; } = new();
    public string Message { get; set; } = string.Empty;
}

public class N8nSectionContext
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Order { get; set; }
    public string Status { get; set; } = GatheringStatuses.NotStarted;
    public int Readiness { get; set; }
    public List<string> Facts { get; set; } = new();
    /// <summary>Only populated for the sections the agent works on this turn (keeps the payload small).</summary>
    public List<N8nFieldContext>? Fields { get; set; }
}

public class N8nFieldContext
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    /// <summary>text | list | table</summary>
    public string Kind { get; set; } = "text";
    public List<string> Columns { get; set; } = new();
    public bool Required { get; set; }
    public string Guidance { get; set; } = string.Empty;
    public string? ExampleOutput { get; set; }
    public string Value { get; set; } = string.Empty;
    /// <summary>agent | user | null</summary>
    public string? Source { get; set; }
}

public class N8nHistoryMessage
{
    public string Role { get; set; } = ConversationRoles.User;
    public string Content { get; set; } = string.Empty;
}

public class N8nConversationResult
{
    public string Reply { get; set; } = string.Empty;
    public AgentQuestion? Question { get; set; }
    public string? CurrentSectionCode { get; set; }
    public List<AgentFact> Facts { get; set; } = new();
    public List<AgentReadiness> SectionReadiness { get; set; } = new();
    public AgentReadyToBuild? ReadyToBuild { get; set; }
    public List<AgentFieldProposal> FieldProposals { get; set; } = new();
}

public class AgentQuestion
{
    public string Text { get; set; } = string.Empty;
    /// <summary>open | single | multi | yesno</summary>
    public string Type { get; set; } = "open";
    public List<string> Options { get; set; } = new();
}

public class AgentFact
{
    public string SectionCode { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public List<string> FieldCodes { get; set; } = new();
}

public class AgentReadiness
{
    public string SectionCode { get; set; } = string.Empty;
    public int Readiness { get; set; }
    public List<string> Missing { get; set; } = new();
}

public class AgentReadyToBuild
{
    public string SectionCode { get; set; } = string.Empty;
    public bool Ready { get; set; }
}

public class AgentFieldProposal
{
    public string FieldCode { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    // Filled by the app so the browser can render and apply the proposal.
    public int? FieldId { get; set; }
    public string? FieldName { get; set; }
}

// ── n8n contracts: webhook/brs-section-builder ──────────────────────────────────

public class N8nSectionBuildRequest
{
    public string SessionId { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string DocumentType { get; set; } = "وثيقة متطلبات الأعمال (BRS)";
    /// <summary>"fields" drafts the section's fields; "use_cases" extracts use cases from the conversation.</summary>
    public string Mode { get; set; } = "fields";
    public string Today { get; set; } = DateTime.Now.ToString("dd/MM/yyyy");
    public N8nSectionContext Section { get; set; } = new();
    /// <summary>Use cases already in the editor (mode "use_cases"), so the extractor only adds or extends.</summary>
    public List<AgentUseCase> ExistingUseCases { get; set; } = new();
    public List<string> Facts { get; set; } = new();
    public List<N8nHistoryMessage> RelatedHistory { get; set; } = new();
    public List<N8nSectionSummary> OtherSections { get; set; } = new();
}

public class N8nSectionSummary
{
    public string Name { get; set; } = string.Empty;
    public List<string> Facts { get; set; } = new();
}

public class N8nSectionBuildResult
{
    public List<AgentBuiltField> Fields { get; set; } = new();
    public List<AgentUseCase> UseCases { get; set; } = new();
    public List<string> OpenPoints { get; set; } = new();
    public string Summary { get; set; } = string.Empty;
}

public class AgentUseCase
{
    /// <summary>UC code of an existing use case this entry extends; empty for a new one.</summary>
    public string? ExistingCode { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Role { get; set; }
    public string? UcType { get; set; }
    public string? Description { get; set; }
    public string? Inputs { get; set; }
    public string? Outputs { get; set; }
    public string? IntegrationPoints { get; set; }
    public string? Notes { get; set; }
}

public class AgentBuiltField
{
    public string FieldCode { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public double? Confidence { get; set; }
}

// ── Agent call outcome ──────────────────────────────────────────────────────────

public enum AgentErrorKind
{
    None,
    Timeout,
    Unavailable,
    InvalidResponse,
    AgentError
}

public sealed class AgentCallOutcome<T> where T : class
{
    public T? Data { get; init; }
    public AgentErrorKind ErrorKind { get; init; }
    /// <summary>English technical detail for logs only; never shown to the user.</summary>
    public string? TechnicalError { get; init; }
    public int LatencyMs { get; init; }
    public string? RawResponse { get; init; }

    public bool Success => Data is not null && ErrorKind == AgentErrorKind.None;

    public static AgentCallOutcome<T> Ok(T data, int latencyMs, string? raw) =>
        new() { Data = data, LatencyMs = latencyMs, RawResponse = raw };

    public static AgentCallOutcome<T> Fail(AgentErrorKind kind, string error, int latencyMs, string? raw = null) =>
        new() { ErrorKind = kind, TechnicalError = error, LatencyMs = latencyMs, RawResponse = raw };
}

// ── SSE events ──────────────────────────────────────────────────────────────────

public class SectionBuildStartedDto
{
    public string SessionId { get; set; } = string.Empty;
    public int SectionId { get; set; }
    public string SectionCode { get; set; } = string.Empty;
    public string SectionName { get; set; } = string.Empty;
}

public class SectionBuiltDto
{
    public string SessionId { get; set; } = string.Empty;
    public int SectionId { get; set; }
    public int SectionIndex { get; set; }
    public string SectionCode { get; set; } = string.Empty;
    public string SectionName { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public List<string> OpenPoints { get; set; } = new();
    public List<string> SkippedUserFields { get; set; } = new();
}

public class SectionBuildFailedDto
{
    public string SessionId { get; set; } = string.Empty;
    public string SectionCode { get; set; } = string.Empty;
    public string SectionName { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}
