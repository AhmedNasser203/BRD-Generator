using System.Text;
using System.Text.Json;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;

namespace DocumentAiGenerator.Services;

/// <summary>
/// Coordinates AI calls for field enhancement and activity generation.
/// Manages context building, prompt selection, and model routing.
/// </summary>
public interface IAiOrchestrationService
{
    Task<N8nFieldProcessingResult> EnhanceFieldAsync(
        GeneratedDocumentFieldDto field,
        List<ContextField> previousFields,
        string projectName,
        string documentType);

    Task<ActivityGenerationResult> GenerateActivityAsync(
        int processId,
        string activityTitle,
        string activityRole,
        string processTitle,
        string processDescription,
        List<ActivityContext> previousActivities,
        DocumentContext documentContext);

    Task<FlowDiagramResult> GenerateFlowDiagramAsync(
        int processId,
        string processTitle,
        string processDescription,
        List<ActivitySummary> activities);
}

public class AiOrchestrationService : IAiOrchestrationService
{
    private static readonly SemaphoreSlim _aiSemaphore = new(3, 3);
    private readonly N8nService _n8nService;
    private readonly IContextBuilderService _contextBuilder;
    private readonly PromptRepository _promptRepository;
    private readonly ILogger<AiOrchestrationService> _logger;

    public AiOrchestrationService(
        N8nService n8nService,
        IContextBuilderService contextBuilder,
        PromptRepository promptRepository,
        ILogger<AiOrchestrationService> logger)
    {
        _n8nService = n8nService;
        _contextBuilder = contextBuilder;
        _promptRepository = promptRepository;
        _logger = logger;
    }

    /// <summary>
    /// Enhance a field using AI with context-aware prompts
    /// </summary>
    public async Task<N8nFieldProcessingResult> EnhanceFieldAsync(
        GeneratedDocumentFieldDto field,
        List<ContextField> previousFields,
        string projectName,
        string documentType)
    {
        try
        {
            // Load field-specific enhanced prompt
            var promptConfig = await _promptRepository.GetFieldPromptAsync(field.FieldCode);

            string systemPrompt;
            if (promptConfig != null && !string.IsNullOrEmpty(promptConfig.EnhancedPrompt))
            {
                // Use enhanced multi-layer prompt
                systemPrompt = BuildContextAwarePrompt(
                    promptConfig.EnhancedPrompt,
                    previousFields,
                    field.FieldValue);
            }
            else
            {
                // Fallback to original prompt
                systemPrompt = field.Prompt;
            }

            // Call n8n with concurrency control
            await _aiSemaphore.WaitAsync();
            try
            {
                var result = await _n8nService.ProcessDocumentFieldWithContextAsync(
                    field, previousFields, projectName, documentType);
                return result;
            }
            finally
            {
                _aiSemaphore.Release();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error orchestrating field enhancement for {FieldCode}", field.FieldCode);
            return new N8nFieldProcessingResult
            {
                Success = false,
                ErrorMessage = ex.Message,
                OriginalValue = field.FieldValue ?? string.Empty,
                EnhancedValue = field.FieldValue ?? string.Empty
            };
        }
    }

    /// <summary>
    /// Generate complete activity data from minimal input (title + role)
    /// </summary>
    public async Task<ActivityGenerationResult> GenerateActivityAsync(
        int processId,
        string activityTitle,
        string activityRole,
        string processTitle,
        string processDescription,
        List<ActivityContext> previousActivities,
        DocumentContext documentContext)
    {
        try
        {
            // Build the AI request payload
            var request = new ActivityGenerationRequest
            {
                ProcessTitle = processTitle,
                ProcessDescription = processDescription,
                ActivityTitle = activityTitle,
                ActivityRole = activityRole,
                PreviousActivities = previousActivities,
                ProjectName = documentContext.ProjectName,
                DocumentContext = documentContext
            };

            // Call n8n activity generator webhook with concurrency control
            await _aiSemaphore.WaitAsync();
            N8nActivityGenerationResponse response;
            try
            {
                response = await _n8nService.GenerateActivityAsync(request);
            }
            finally
            {
                _aiSemaphore.Release();
            }

            if (!response.Success)
            {
                return new ActivityGenerationResult
                {
                    Success = false,
                    Error = response.Error
                };
            }

            // Parse response into structured data
            if (!response.Data.HasValue)
            {
                return new ActivityGenerationResult
                {
                    Success = false,
                    Error = "No data returned from AI service"
                };
            }

            var result = ParseActivityResponse(response.Data.Value);
            result.Success = true;
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating activity for process {ProcessId}", processId);
            return new ActivityGenerationResult
            {
                Success = false,
                Error = ex.Message
            };
        }
    }

    /// <summary>
    /// Generate Mermaid flow diagram from process description and activities
    /// </summary>
    public async Task<FlowDiagramResult> GenerateFlowDiagramAsync(
        int processId,
        string processTitle,
        string processDescription,
        List<ActivitySummary> activities)
    {
        try
        {
            var request = new FlowDiagramRequest
            {
                ProcessTitle = processTitle,
                ProcessDescription = processDescription,
                Activities = activities
            };

            // Concurrency control for AI calls
            await _aiSemaphore.WaitAsync();
            N8nFlowDiagramResponse response;
            try
            {
                response = await _n8nService.GenerateFlowDiagramAsync(request);
            }
            finally
            {
                _aiSemaphore.Release();
            }

            if (!response.Success)
            {
                return new FlowDiagramResult
                {
                    Success = false,
                    Error = response.Error
                };
            }

            return new FlowDiagramResult
            {
                Success = true,
                MermaidCode = response.Data?.MermaidCode,
                IsValid = response.Data?.IsValid ?? false
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating flow diagram for process {ProcessId}", processId);
            return new FlowDiagramResult
            {
                Success = false,
                Error = ex.Message
            };
        }
    }

    /// <summary>
    /// Build context-aware prompt by injecting previous field values
    /// </summary>
    private static string BuildContextAwarePrompt(
        string basePrompt,
        List<ContextField> previousFields,
        string currentValue)
    {
        var sb = new StringBuilder();

        // Add context section
        sb.AppendLine("# السياق من الحقول المكتملة سابقاً");
        sb.AppendLine();

        var sameSection = previousFields.Where(f => f.IsSameSection).ToList();
        var otherSections = previousFields.Where(f => !f.IsSameSection).ToList();

        if (sameSection.Any())
        {
            sb.AppendLine("## في هذا القسم:");
            foreach (var field in sameSection)
            {
                sb.AppendLine($"- **{field.FieldDisplayName}**: {Truncate(field.AiEnhancedValue, 200)}");
            }
            sb.AppendLine();
        }

        if (otherSections.Any())
        {
            sb.AppendLine("## في الأقسام الأخرى:");
            foreach (var field in otherSections.Take(5)) // Limit to avoid token bloat
            {
                sb.AppendLine($"- **{field.SectionName} / {field.FieldDisplayName}**: {Truncate(field.AiEnhancedValue, 100)}");
            }
            sb.AppendLine();
        }

        // Add base prompt
        sb.AppendLine("# تعليمات توليد المحتوى");
        sb.AppendLine(basePrompt);
        sb.AppendLine();

        // Add current value to enhance
        sb.AppendLine("## القيمة الحالية للتحسين:");
        sb.AppendLine(currentValue);

        return sb.ToString();
    }

    private static string Truncate(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength) return value;
        return value[..maxLength] + "...";
    }

    private static ActivityGenerationResult ParseActivityResponse(JsonElement data)
    {
        var result = new ActivityGenerationResult();

        if (data.TryGetProperty("activityCode", out var code))
            result.ActivityCode = code.GetString();
        if (data.TryGetProperty("title", out var title))
            result.Title = title.GetString();
        if (data.TryGetProperty("role", out var role))
            result.Role = role.GetString();
        if (data.TryGetProperty("inputs", out var inputs))
            result.Inputs = inputs.GetString();
        if (data.TryGetProperty("outputs", out var outputs))
            result.Outputs = outputs.GetString();
        if (data.TryGetProperty("description", out var desc))
            result.Description = desc.GetString();
        if (data.TryGetProperty("integrationPoints", out var integration))
            result.IntegrationPoints = integration.GetString();
        if (data.TryGetProperty("reportingRequirements", out var reporting))
            result.ReportingRequirements = reporting.GetString();
        if (data.TryGetProperty("notes", out var notes))
            result.Notes = notes.GetString();

        // Parse business rules
        if (data.TryGetProperty("businessRules", out var rulesElem) && rulesElem.ValueKind == JsonValueKind.Array)
        {
            foreach (var rule in rulesElem.EnumerateArray())
            {
                result.BusinessRules.Add(new BusinessRuleInputDto
                {
                    RuleCode = rule.TryGetProperty("code", out var rc) ? rc.GetString() : null,
                    RuleText = rule.TryGetProperty("text", out var rt) ? rt.GetString() : null
                });
            }
        }

        // Parse screen fields
        if (data.TryGetProperty("screenFields", out var fieldsElem) && fieldsElem.ValueKind == JsonValueKind.Array)
        {
            foreach (var field in fieldsElem.EnumerateArray())
            {
                result.ScreenFields.Add(new ScreenFieldInputDto
                {
                    FieldCode = field.TryGetProperty("code", out var fc) ? fc.GetString() : null,
                    FieldTitle = field.TryGetProperty("title", out var ft) ? ft.GetString() : null,
                    FieldType = field.TryGetProperty("type", out var ftype) ? ftype.GetString() : "Text",
                    IsMandatory = field.TryGetProperty("isMandatory", out var im) && im.GetBoolean()
                });
            }
        }

        // Parse system messages
        if (data.TryGetProperty("systemMessages", out var msgsElem) && msgsElem.ValueKind == JsonValueKind.Array)
        {
            foreach (var msg in msgsElem.EnumerateArray())
            {
                result.SystemMessages.Add(new SystemMessageInputDto
                {
                    MessageCode = msg.TryGetProperty("code", out var mc) ? mc.GetString() : null,
                    MessageText = msg.TryGetProperty("text", out var mt) ? mt.GetString() : null,
                    MessageType = msg.TryGetProperty("type", out var mtype) ? mtype.GetString() : "Info",
                    Channel = msg.TryGetProperty("channel", out var ch) ? ch.GetString() : "Screen"
                });
            }
        }

        return result;
    }
}

// Request/Response models
public class ActivityGenerationRequest
{
    public string ProcessTitle { get; set; } = string.Empty;
    public string ProcessDescription { get; set; } = string.Empty;
    public string ActivityTitle { get; set; } = string.Empty;
    public string ActivityRole { get; set; } = string.Empty;
    public List<ActivityContext> PreviousActivities { get; set; } = new();
    public string ProjectName { get; set; } = string.Empty;
    public DocumentContext DocumentContext { get; set; } = new();
}

public class ActivityContext
{
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
}

public class DocumentContext
{
    public string ProjectName { get; set; } = string.Empty;
    public string BusinessNeed { get; set; } = string.Empty;
    public List<string> Objectives { get; set; } = new();
    public List<string> Roles { get; set; } = new();
}

public class ActivityGenerationResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public string? ActivityCode { get; set; }
    public string? Title { get; set; }
    public string? Role { get; set; }
    public string? Inputs { get; set; }
    public string? Outputs { get; set; }
    public string? Description { get; set; }
    public string? IntegrationPoints { get; set; }
    public string? ReportingRequirements { get; set; }
    public string? Notes { get; set; }
    public List<BusinessRuleInputDto> BusinessRules { get; set; } = new();
    public List<ScreenFieldInputDto> ScreenFields { get; set; } = new();
    public List<SystemMessageInputDto> SystemMessages { get; set; } = new();
}

public class FlowDiagramRequest
{
    public string ProcessTitle { get; set; } = string.Empty;
    public string ProcessDescription { get; set; } = string.Empty;
    public List<ActivitySummary> Activities { get; set; } = new();
}

public class ActivitySummary
{
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
}

public class FlowDiagramResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public string? MermaidCode { get; set; }
    public bool IsValid { get; set; }
}

public class N8nActivityGenerationResponse
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public JsonElement? Data { get; set; }
}

public class N8nFlowDiagramResponse
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public FlowDiagramData? Data { get; set; }
}

public class FlowDiagramData
{
    public string? MermaidCode { get; set; }
    public bool IsValid { get; set; }
}
