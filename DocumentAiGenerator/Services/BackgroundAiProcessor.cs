using System.Diagnostics;
using System.Text.Json;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;

namespace DocumentAiGenerator.Services;

/// <summary>
/// Processes section fields with AI in the background after section submission.
/// Uses SemaphoreSlim(3) to limit concurrent n8n calls and pushes SSE events
/// to the submitting user as each field completes.
/// </summary>
public class BackgroundAiProcessor
{
    private readonly SseConnectionManager _sseMgr;
    private readonly DynamicDocumentGenerator _documentGenerator;
    private readonly GeneratedDocumentRepository _generatedDocumentRepository;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<BackgroundAiProcessor> _logger;

    private static readonly SemaphoreSlim _n8nSemaphore = new(3, 3);

    public BackgroundAiProcessor(
        SseConnectionManager sseMgr,
        DynamicDocumentGenerator documentGenerator,
        GeneratedDocumentRepository generatedDocumentRepository,
        IServiceScopeFactory serviceScopeFactory,
        ILogger<BackgroundAiProcessor> logger)
    {
        _sseMgr = sseMgr;
        _documentGenerator = documentGenerator;
        _generatedDocumentRepository = generatedDocumentRepository;
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Launches background AI processing for all AI-eligible fields in a section.
    /// Fields with DataProcessingTypeId == 2 are sent to n8n; others are skipped.
    /// Results are pushed via SSE to the connected user.
    /// </summary>
    public void ProcessSectionFieldsAsync(
        string sessionId,
        int sectionId,
        List<GeneratedDocumentFieldDto> fields,
        string userId,
        string? projectName = null,
        string? documentType = null)
    {
        // Fire-and-forget — caller does not await this
        _ = Task.Run(async () =>
        {
            var aiFields = fields.Where(f => f.DataProcessingTypeId == 2).ToList();

            if (aiFields.Count == 0)
            {
                _logger.LogInformation("Section {SectionId} in session {SessionId} has no AI fields — skipping background processor", sectionId, sessionId);
                _sseMgr.Push(userId, "SectionAiComplete", new SectionAiCompleteDto
                {
                    SessionId = sessionId,
                    SectionId = sectionId,
                    ProcessedCount = 0,
                    FailedCount = 0
                });
                return;
            }

            // T038: use tighter concurrency limit for large sections (10+ AI fields)
            // to avoid overwhelming n8n with simultaneous requests
            var semaphore = aiFields.Count >= 10
                ? new SemaphoreSlim(2, 2)
                : _n8nSemaphore;

            _logger.LogInformation("Background AI processor starting for session {SessionId}, section {SectionId}, {FieldCount} fields (concurrency={Limit})",
                sessionId, sectionId, aiFields.Count, aiFields.Count >= 10 ? 2 : 3);

            var tasks = aiFields.Select(field => ProcessSingleFieldAsync(
                field, sessionId, sectionId, userId, projectName, documentType,
                semaphore)).ToList();

            // Run with concurrency limit — each task acquires the semaphore internally
            var results = await Task.WhenAll(tasks);

            int processedCount = results.Count(r => r == FieldResult.Processed);
            int failedCount    = results.Count(r => r == FieldResult.Failed);

            _logger.LogInformation("Background AI complete for session {SessionId}, section {SectionId}: {ProcessedCount} processed, {FailedCount} failed", sessionId, sectionId, processedCount, failedCount);

            // Notify client that all fields for this section are done
            _sseMgr.Push(userId, "SectionAiComplete", new SectionAiCompleteDto
            {
                SessionId = sessionId,
                SectionId = sectionId,
                ProcessedCount = processedCount,
                FailedCount = failedCount
            });

            // Update wizard AI counts in state
            using var scope = _serviceScopeFactory.CreateScope();
            var wizardStateService = scope.ServiceProvider.GetRequiredService<WizardStateService>();
            await wizardStateService.UpdateSectionAiCountsAsync(sessionId, sectionId);
        });
    }

    private enum FieldResult { Processed, Failed }

    private async Task<FieldResult> ProcessSingleFieldAsync(
        GeneratedDocumentFieldDto field,
        string sessionId,
        int sectionId,
        string userId,
        string? projectName,
        string? documentType,
        SemaphoreSlim semaphore)
    {
        await semaphore.WaitAsync();
        var sw = Stopwatch.StartNew();

        try
        {
            // Mark field as processing (status = 1)
            await _generatedDocumentRepository.UpdateFieldAiStatusAsync(field.GeneratedFieldId, 1);

            var result = await TryProcessFieldAsync(field, projectName, documentType);

            // T037: one automatic retry after 5 seconds on failure
            if (!result.Success || string.IsNullOrWhiteSpace(result.EnhancedValue))
            {
                _logger.LogWarning("Field {FieldId} first attempt failed — retrying in 5 s (session {SessionId})", field.FieldId, sessionId);
                await Task.Delay(5_000);
                result = await TryProcessFieldAsync(field, projectName, documentType);
            }

            sw.Stop();

            if (result.Success && !string.IsNullOrWhiteSpace(result.EnhancedValue))
            {
                // Serialize contradictions/suggestions for DB storage. Force camelCase so the
                // browser-side renderer (which reads c.conflictingField / c.description) can
                // pick up the values — without this the popup renders empty bullets.
                var camel = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
                string? contradictionsJson = result.Contradictions?.Count > 0
                    ? JsonSerializer.Serialize(result.Contradictions, camel)
                    : null;
                string? suggestionsJson = result.Suggestions?.Count > 0
                    ? JsonSerializer.Serialize(result.Suggestions, camel)
                    : null;

                // Persist AI result and mark complete (status = 2)
                await _generatedDocumentRepository.UpdateFieldAiResultAsync(
                    field.GeneratedFieldId,
                    result.EnhancedValue,
                    2,
                    DateTime.UtcNow,
                    contradictionsJson,
                    suggestionsJson);

                _sseMgr.Push(userId, "FieldProcessingComplete", new FieldProcessingCompleteDto
                {
                    SessionId = sessionId,
                    FieldId = field.FieldId,
                    SectionId = sectionId,
                    EnhancedValue = result.EnhancedValue,
                    ProcessingTimeMs = (int)sw.ElapsedMilliseconds
                });

                return FieldResult.Processed;
            }
            else
            {
                // Both attempts failed — mark failed (status = 3)
                await _generatedDocumentRepository.UpdateFieldAiStatusAsync(field.GeneratedFieldId, 3, DateTime.UtcNow);

                _sseMgr.Push(userId, "FieldProcessingFailed", new FieldProcessingFailedDto
                {
                    SessionId = sessionId,
                    FieldId = field.FieldId,
                    SectionId = sectionId,
                    ErrorMessage = result.ErrorMessage ?? "AI processing returned empty result after retry"
                });

                return FieldResult.Failed;
            }
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex, "Unhandled error processing field {FieldId} (generatedFieldId={GeneratedFieldId}) in session {SessionId}", field.FieldId, field.GeneratedFieldId, sessionId);

            try
            {
                await _generatedDocumentRepository.UpdateFieldAiStatusAsync(field.GeneratedFieldId, 3, DateTime.UtcNow);
            }
            catch (Exception dbEx)
            {
                _logger.LogError(dbEx, "Failed to mark field {GeneratedFieldId} as failed after processing error", field.GeneratedFieldId);
            }

            _sseMgr.Push(userId, "FieldProcessingFailed", new FieldProcessingFailedDto
            {
                SessionId = sessionId,
                FieldId = field.FieldId,
                SectionId = sectionId,
                ErrorMessage = ex.Message
            });

            return FieldResult.Failed;
        }
        finally
        {
            semaphore.Release();
        }
    }

    /// <summary>
    /// Calls ProcessFieldWithN8nAsync and returns a safe result (never throws).
    /// </summary>
    private async Task<N8nFieldProcessingResult> TryProcessFieldAsync(
        GeneratedDocumentFieldDto field,
        string? projectName,
        string? documentType)
    {
        try
        {
            return await _documentGenerator.ProcessFieldWithN8nAsync(field, projectName, documentType);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ProcessFieldWithN8nAsync threw for field {FieldId}", field.FieldId);
            return new N8nFieldProcessingResult { Success = false, ErrorMessage = ex.Message };
        }
    }
}
