using System.Text.Json;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;

namespace DocumentAiGenerator.Services;

/// <summary>
/// Manages the wizard navigation state for document builder sessions.
/// The state is stored as JSON in Sessions.WizardState and tracks section
/// completion, current position, and AI processing progress.
/// </summary>
public class WizardStateService
{
    private readonly SessionRepository _sessionRepository;
    private readonly GeneratedDocumentRepository _generatedDocumentRepository;
    private readonly ILogger<WizardStateService> _logger;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public WizardStateService(
        SessionRepository sessionRepository,
        GeneratedDocumentRepository generatedDocumentRepository,
        ILogger<WizardStateService> logger)
    {
        _sessionRepository = sessionRepository;
        _generatedDocumentRepository = generatedDocumentRepository;
        _logger = logger;
    }

    /// <summary>
    /// Initialize wizard state for a new session with the selected sections.
    /// Call this immediately after session creation.
    /// </summary>
    public async Task InitializeWizardStateAsync(string sessionId, List<SectionDto> sections)
    {
        var state = new WizardStateDto
        {
            CurrentSectionIndex = 0,
            ActiveTab = "input",
            Sections = sections
                .OrderBy(s => s.Id)
                .Select(s => new WizardSectionDto
                {
                    SectionId = s.Id,
                    DisplayName = s.DisplayName,
                    SortOrder = s.Id,
                    Status = "not_started",
                    FieldCount = s.FieldCount,
                    CompletedFieldCount = 0,
                    AiProcessedFieldCount = 0
                })
                .ToList()
        };

        var json = JsonSerializer.Serialize(state, _jsonOptions);
        await _sessionRepository.UpdateWizardStateAsync(sessionId, json);
        _logger.LogInformation("Initialized wizard state for session {SessionId} with {SectionCount} sections", sessionId, sections.Count);
    }

    /// <summary>
    /// Get the current wizard state for a session.
    /// Returns null if the session has no wizard state (legacy session).
    /// </summary>
    public async Task<WizardStateDto?> GetWizardStateAsync(string sessionId)
    {
        var json = await _sessionRepository.GetWizardStateAsync(sessionId);
        if (string.IsNullOrEmpty(json)) return null;

        try
        {
            return JsonSerializer.Deserialize<WizardStateDto>(json, _jsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Failed to deserialize wizard state for session {SessionId}", sessionId);
            return null;
        }
    }

    /// <summary>
    /// Update the status of a specific section.
    /// Status values: not_started | in_progress | complete
    /// </summary>
    public async Task UpdateSectionStatusAsync(string sessionId, int sectionId, string status)
    {
        var state = await GetWizardStateAsync(sessionId);
        if (state == null)
        {
            _logger.LogWarning("Cannot update section status — no wizard state found for session {SessionId}", sessionId);
            return;
        }

        var section = state.Sections.FirstOrDefault(s => s.SectionId == sectionId);
        if (section != null)
        {
            section.Status = status;
            await PersistStateAsync(sessionId, state);
        }
    }

    /// <summary>
    /// Advance the wizard to the next section.
    /// </summary>
    public async Task SetCurrentSectionAsync(string sessionId, int sectionIndex)
    {
        var state = await GetWizardStateAsync(sessionId);
        if (state == null) return;

        state.CurrentSectionIndex = Math.Clamp(sectionIndex, 0, state.Sections.Count);
        await PersistStateAsync(sessionId, state);
    }

    /// <summary>
    /// Mark a section complete and advance to the next index in a single DB read+write.
    /// Returns the updated state.
    /// </summary>
    public async Task<WizardStateDto?> CompleteSectionAndAdvanceAsync(string sessionId, int sectionId)
    {
        var state = await GetWizardStateAsync(sessionId);
        if (state == null) return null;

        var section = state.Sections.FirstOrDefault(s => s.SectionId == sectionId);
        if (section != null)
            section.Status = "complete";

        state.CurrentSectionIndex = Math.Clamp(state.CurrentSectionIndex + 1, 0, state.Sections.Count);
        await PersistStateAsync(sessionId, state);
        return state;
    }

    /// <summary>
    /// Update AI processing counts for a section based on the latest DB status.
    /// Called by BackgroundAiProcessor after each field completes.
    /// </summary>
    public async Task UpdateSectionAiCountsAsync(string sessionId, int sectionId)
    {
        var state = await GetWizardStateAsync(sessionId);
        if (state == null) return;

        var section = state.Sections.FirstOrDefault(s => s.SectionId == sectionId);
        if (section == null) return;

        var fields = await _generatedDocumentRepository.GetFieldsBySectionAsync(sessionId, sectionId);
        var fieldList = fields.ToList();
        section.CompletedFieldCount = fieldList.Count;
        section.AiProcessedFieldCount = fieldList.Count(f => f.AiProcessingStatus == 2 || f.AiProcessingStatus == 3);

        await PersistStateAsync(sessionId, state);
    }

    /// <summary>
    /// Returns true when all selected sections have status == "complete".
    /// </summary>
    public async Task<bool> IsAllSectionsCompleteAsync(string sessionId)
    {
        var state = await GetWizardStateAsync(sessionId);
        if (state == null) return false;
        return state.Sections.All(s => s.Status == "complete");
    }

    /// <summary>
    /// Build the review summary for the Review &amp; Finalize screen.
    /// </summary>
    public async Task<ReviewSummaryDto> GetReviewSummaryAsync(string sessionId, string projectName)
    {
        var state = await GetWizardStateAsync(sessionId);
        var counts = await _generatedDocumentRepository.GetAiProcessingCountsAsync(sessionId);
        var allFields = (await _generatedDocumentRepository.GetAllFieldsForPreviewAsync(sessionId)).ToList();

        int totalFields = counts.Values.Sum();
        int aiProcessed = counts.GetValueOrDefault(2) + counts.GetValueOrDefault(3);
        int aiPending = counts.GetValueOrDefault(0) + counts.GetValueOrDefault(1);
        int aiFailed = counts.GetValueOrDefault(3);

        // Word count from all available content
        int wordCount = allFields
            .Select(f => (string?)f.AiEnhancedValue ?? (string?)f.FieldValue ?? "")
            .Sum(v => v.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);

        var sections = state?.Sections ?? new List<WizardSectionDto>();

        return new ReviewSummaryDto
        {
            SessionId = sessionId,
            ProjectName = projectName,
            TotalSections = sections.Count,
            CompleteSections = sections.Count(s => s.Status == "complete"),
            TotalFields = totalFields,
            AiProcessedFields = aiProcessed,
            AiPendingFields = aiPending,
            AiFailedFields = aiFailed,
            WordCount = wordCount,
            IsReadyToFinalize = sections.All(s => s.Status == "complete") && aiPending == 0,
            Sections = sections.Select(s => new ReviewSectionDto
            {
                SectionId = s.SectionId,
                DisplayName = s.DisplayName,
                Status = s.Status,
                FieldCount = s.FieldCount,
                AiProcessedCount = s.AiProcessedFieldCount
            }).ToList()
        };
    }

    private async Task PersistStateAsync(string sessionId, WizardStateDto state)
    {
        var json = JsonSerializer.Serialize(state, _jsonOptions);
        await _sessionRepository.UpdateWizardStateAsync(sessionId, json);
    }
}
