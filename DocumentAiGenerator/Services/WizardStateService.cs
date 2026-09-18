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
    private readonly UseCaseRepository _useCaseRepository;
    private readonly ILogger<WizardStateService> _logger;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public WizardStateService(
        SessionRepository sessionRepository,
        GeneratedDocumentRepository generatedDocumentRepository,
        UseCaseRepository useCaseRepository,
        ILogger<WizardStateService> logger)
    {
        _sessionRepository = sessionRepository;
        _generatedDocumentRepository = generatedDocumentRepository;
        _useCaseRepository = useCaseRepository;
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
                .OrderBy(s => s.SortOrder).ThenBy(s => s.Id)
                .Select(s => new WizardSectionDto
                {
                    SectionId = s.Id,
                    DisplayName = s.DisplayName,
                    Code = s.Code ?? string.Empty,
                    SortOrder = s.SortOrder,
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
    /// If no stored JSON exists, reconstructs state from the GeneratedSections in the DB
    /// (handles sessions created via scripts or the legacy API).
    /// </summary>
    public async Task<WizardStateDto?> GetWizardStateAsync(string sessionId)
    {
        var json = await _sessionRepository.GetWizardStateAsync(sessionId);
        if (!string.IsNullOrEmpty(json))
        {
            try
            {
                var state = JsonSerializer.Deserialize<WizardStateDto>(json, _jsonOptions);
                if (state != null)
                    state = await RefreshSectionNamesAsync(sessionId, state);
                return state;
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize wizard state for session {SessionId}", sessionId);
            }
        }

        // Fallback: reconstruct wizard state from GeneratedSections and GeneratedFields
        return await RebuildWizardStateFromDbAsync(sessionId);
    }

    /// <summary>
    /// Freshen section DisplayNames in wizard state from the live Sections table.
    /// If any name changed (e.g. after a DB migration), the updated state is persisted.
    /// </summary>
    private async Task<WizardStateDto> RefreshSectionNamesAsync(string sessionId, WizardStateDto state)
    {
        try
        {
            var ids = state.Sections.Select(s => s.SectionId).ToList();
            var freshNames = await _sessionRepository.GetSectionDisplayNamesByIdsAsync(ids);
            bool changed = false;
            foreach (var section in state.Sections)
            {
                if (freshNames.TryGetValue(section.SectionId, out var newName)
                    && !string.IsNullOrEmpty(newName)
                    && section.DisplayName != newName)
                {
                    section.DisplayName = newName;
                    changed = true;
                }
            }
            if (changed)
                await _sessionRepository.UpdateWizardStateAsync(sessionId, JsonSerializer.Serialize(state, _jsonOptions));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to refresh section names for session {SessionId} — using stored names", sessionId);
        }
        return state;
    }

    private async Task<WizardStateDto?> RebuildWizardStateFromDbAsync(string sessionId)
    {
        try
        {
            var allFields = (await _generatedDocumentRepository.GetGeneratedFieldsAsync(sessionId)).ToList();
            if (allFields.Count == 0) return null;

            // Group by section, preserve sort order
            var sectionGroups = allFields
                .Where(f => !string.IsNullOrWhiteSpace(f.DisplayName) && f.SectionId.HasValue)
                .GroupBy(f => new { f.SectionId, SectionName = f.SectionName ?? "عام" })
                .OrderBy(g => allFields.First(f => f.SectionId == g.Key.SectionId).SectionId)
                .ToList();

            if (sectionGroups.Count == 0) return null;

            var sections = sectionGroups.Select((g, idx) =>
            {
                var fields = g.ToList();
                int completedCount = fields.Count(f => !string.IsNullOrWhiteSpace(f.AiEnhancedValue ?? f.FieldValue));
                return new WizardSectionDto
                {
                    SectionId = g.Key.SectionId!.Value,
                    DisplayName = g.Key.SectionName,
                    SortOrder = idx,
                    Status = completedCount > 0 ? "complete" : "not_started",
                    FieldCount = fields.Count,
                    CompletedFieldCount = completedCount,
                    AiProcessedFieldCount = fields.Count(f => !string.IsNullOrWhiteSpace(f.AiEnhancedValue))
                };
            }).ToList();

            var state = new WizardStateDto
            {
                CurrentSectionIndex = sections.Count, // past-the-end → all complete
                ActiveTab = "input",
                Sections = sections
            };

            // Persist so future calls are fast
            var rebuilt = JsonSerializer.Serialize(state, _jsonOptions);
            await _sessionRepository.UpdateWizardStateAsync(sessionId, rebuilt);
            _logger.LogInformation("Rebuilt wizard state for session {SessionId} from {Count} sections", sessionId, sections.Count);
            return state;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to rebuild wizard state for session {SessionId}", sessionId);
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
            await ApplyFieldCountsAsync(sessionId, section);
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

        var index = state.Sections.FindIndex(s => s.SectionId == sectionId);
        if (index >= 0)
        {
            state.Sections[index].Status = "complete";
            await ApplyFieldCountsAsync(sessionId, state.Sections[index]);
        }

        // Advance from the saved section, not from the stored index: sections are often opened out of order
        // (chat hand-off, rail, previous button), and a stale index re-opened the section that was just saved.
        state.CurrentSectionIndex = Math.Clamp((index >= 0 ? index : state.CurrentSectionIndex) + 1, 0, state.Sections.Count);
        await PersistStateAsync(sessionId, state);
        return state;
    }

    /// <summary>
    /// Refresh one section's filled/AI counts from the DB. Only UpdateSectionAiCountsAsync used to set these,
    /// so the rail kept reporting 0/15 for a document whose sections the agent had already filled.
    /// </summary>
    private async Task ApplyFieldCountsAsync(string sessionId, WizardSectionDto section)
    {
        var fields = (await _generatedDocumentRepository.GetFieldsBySectionAsync(sessionId, section.SectionId)).ToList();
        if (fields.Count == 0) return;

        section.CompletedFieldCount = fields.Count(f => !string.IsNullOrWhiteSpace(f.AiEnhancedValue ?? f.FieldValue));
        section.AiProcessedFieldCount = fields.Count(f => f.AiProcessingStatus == 2 || f.AiProcessingStatus == 3);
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

        // Use Cases live in their own table (UseCases / Uc*) — not in GeneratedFields — so the
        // wizard state reports 0 fields for the USE_CASES section. Substitute the actual UC count
        // and treat each UC as "AI-processed" once it has business rules + system messages populated.
        var ucs = await _useCaseRepository.GetUseCasesBySessionIdAsync(sessionId);
        int ucTotal = ucs.Count;
        int ucEnriched = 0;
        if (ucTotal > 0)
        {
            foreach (var u in ucs)
            {
                var detail = await _useCaseRepository.GetUseCaseByIdAsync(u.Id);
                if (detail == null) continue;
                bool enriched = detail.BusinessRules.Count > 0
                    && detail.SystemMessages.Count > 0
                    && (detail.UcType == "action-only" || detail.ScreenFields.Count > 0);
                if (enriched) ucEnriched++;
            }
        }

        bool IsUseCasesSection(WizardSectionDto s) =>
            string.Equals(s.Code, "USE_CASES", StringComparison.OrdinalIgnoreCase)
            || (s.DisplayName ?? string.Empty).Contains("حالات الاستخدام");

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
            Sections = sections.Select(s =>
            {
                if (IsUseCasesSection(s))
                {
                    return new ReviewSectionDto
                    {
                        SectionId = s.SectionId,
                        DisplayName = s.DisplayName,
                        Status = ucTotal > 0 && ucEnriched == ucTotal ? "complete" : s.Status,
                        FieldCount = ucTotal,
                        AiProcessedCount = ucEnriched
                    };
                }
                return new ReviewSectionDto
                {
                    SectionId = s.SectionId,
                    DisplayName = s.DisplayName,
                    Status = s.Status,
                    FieldCount = s.FieldCount,
                    AiProcessedCount = s.AiProcessedFieldCount
                };
            }).ToList()
        };
    }

    private async Task PersistStateAsync(string sessionId, WizardStateDto state)
    {
        var json = JsonSerializer.Serialize(state, _jsonOptions);
        await _sessionRepository.UpdateWizardStateAsync(sessionId, json);
    }
}
