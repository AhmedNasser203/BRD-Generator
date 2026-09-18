// Services/ChatService.cs - Updated with Dynamic Fields Support
using System.Data;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Dapper;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using Microsoft.IdentityModel.Tokens;
using System.Reflection.Metadata;

namespace DocumentAiGenerator.Services
{
    public class ChatService
    {
        private readonly BookmarkRepository _bookmarkRepository;
        private readonly N8nService _n8nService;
        private readonly ILogger<ChatService> _logger;
        private readonly DynamicSessionManager _dynamicSessionManager;
        private readonly SessionRepository _sessionRepository;
        private readonly DynamicTemplateService _templateService;
        private readonly DynamicDocumentGenerator _dynamicDocumentGenerator;
        private readonly GeneratedDocumentService _generatedDocumentService;
        private readonly DynamicFieldsRepository _dynamicFieldsRepository;
        private readonly GeneratedDocumentRepository _generatedDocumentRepository;
        private readonly WizardStateService _wizardStateService;
        private readonly BackgroundAiProcessor _backgroundAiProcessor;

        public ChatService(
            BookmarkRepository bookmarkRepository,
            N8nService n8nService,
            DynamicSessionManager dynamicSessionManager,
            SessionRepository sessionRepository,
            DynamicTemplateService templateService,
            DynamicDocumentGenerator dynamicDocumentGenerator,
            GeneratedDocumentService generatedDocumentService,
            DynamicFieldsRepository dynamicFieldsRepository,
            GeneratedDocumentRepository generatedDocumentRepository,
            WizardStateService wizardStateService,
            BackgroundAiProcessor backgroundAiProcessor,
            ILogger<ChatService> logger)
        {
            _bookmarkRepository = bookmarkRepository;
            _n8nService = n8nService;
            _dynamicSessionManager = dynamicSessionManager;
            _sessionRepository = sessionRepository;
            _templateService = templateService;
            _dynamicDocumentGenerator = dynamicDocumentGenerator;
            _generatedDocumentService = generatedDocumentService;
            _dynamicFieldsRepository = dynamicFieldsRepository;
            _generatedDocumentRepository = generatedDocumentRepository;
            _wizardStateService = wizardStateService;
            _backgroundAiProcessor = backgroundAiProcessor;
            _logger = logger;
        }

        #region Document Types and Sections

        /// <summary>
        /// الحصول على أنواع الوثائق النشطة
        /// </summary>
        public async Task<List<TemplateDto>> GetActiveTemplatesAsync()
        {
            try
            {
                return await _templateService.GetActiveTemplatesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving active document types");
                throw;
            }
        }

        /// <summary>
        /// الحصول على قوالب نوع وثيقة معين
        /// </summary>
        public async Task<List<SectionDto>> GetSectionsAsync(int templateId)
        {
            try
            {
                return await _templateService.GetSectionsByTemplateAsync(templateId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting document sections for type {TemplateId}", templateId);
                throw;
            }
        }

        #endregion

        #region Document Sessions

        /// <summary>
        /// بدء جلسة وثيقة ديناميكية جديدة
        /// </summary>
        public async Task<Session> StartDynamicSessionAsync(string sessionId, string userId, StartSessionRequest request)
        {
            try
            {
                return await _dynamicSessionManager.StartSessionAsync(sessionId, userId, request);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error starting dynamic document session for user {UserId}", userId);
                throw;
            }
        }

        /// <summary>
        /// معالجة حقل ديناميكي
        /// </summary>
        public async Task<SessionProgressDto> ProcessDynamicFieldAsync(string userId, ProcessFieldRequest request)
        {
            try
            {
                return await _dynamicSessionManager.ProcessFieldAsync(userId, request);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing dynamic field for user {UserId}", userId);
                throw;
            }
        }

        /// <summary>
        /// توليد وثيقة ديناميكية
        /// </summary>
        public async Task<GeneratedDocument> GenerateDynamicDocumentAsync(string sessionId, string userId, GenerateDocumentRequest request)
        {
            try
            {
                var session = await _sessionRepository.GetSessionAsync(sessionId, userId);
                if (session == null)
                {
                    throw new InvalidOperationException("Session not found");
                }

                // The document is assembled from the stored values. Re-running every field through the AI here took
                // minutes and overwrote drafted and analyst-edited content with unreviewed rewrites.
                var built = await _generatedDocumentService.BuildDocumentContentAsync(sessionId);
                if (built)
                {
                    GeneratedDocument document = await _generatedDocumentService.GetDocumentBySessionIdAsync(sessionId);
                    if (document == null)
                    {
                        throw new InvalidOperationException("Document not found");
                    }
                    return document;

                }
                else
                {
                    throw new InvalidOperationException("Error: Can't Generate this document");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating dynamic document for session {SessionId}", sessionId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على تقدم الجلسة
        /// </summary>
        public async Task<SessionProgressDto> GetSessionProgressAsync(string sessionId, string userId)
        {
            try
            {
                return await _dynamicSessionManager.GetSessionProgressAsync(sessionId, userId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting session progress for session {SessionId}", sessionId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على جلسة وثيقة
        /// </summary>
        public async Task<Session> GetSessionAsync(string sessionId, string userId)
        {
            try
            {
                return await _sessionRepository.GetSessionAsync(sessionId, userId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting document session {SessionId} for user {UserId}", sessionId, userId);
                throw;
            }
        }

        public async Task<Session?> GetSessionBySessionIdAsync(string sessionId)
        {
            try
            {
                return await _sessionRepository.GetSessionBySessionIdAsync(sessionId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting session {SessionId}", sessionId);
                return null;
            }
        }

        /// <summary>
        /// الحصول على جلسات الوثائق للمستخدم
        /// </summary>
        public async Task<List<Session>> GetUserSessionsAsync(string userId)
        {
            try
            {
                return await _sessionRepository.GetUserSessionsAsync(userId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting document sessions for user {UserId}", userId);
                throw;
            }
        }

        /// <summary>
        /// تحديث عنوان جلسة وثيقة
        /// </summary>
        public async Task<bool> UpdateSessionTitleAsync(string sessionId, string userId, string title)
        {
            try
            {
                var session = await _sessionRepository.GetSessionAsync(sessionId, userId);
                if (session == null)
                {
                    return false;
                }

                session.ProjectName = title;
                session.LastUpdated = DateTime.UtcNow;

                return await _sessionRepository.UpdateSessionAsync(session);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating document session title for session {SessionId}", sessionId);
                throw;
            }
        }

        /// <summary>
        /// حذف جلسة وثيقة
        /// </summary>
        public async Task<bool> DeleteSessionAsync(string sessionId, string userId)
        {
            try
            {
                return await _sessionRepository.DeleteSessionAsync(sessionId, userId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting document session {SessionId} for user {UserId}", sessionId, userId);
                throw;
            }
        }

        #endregion

        #region Dynamic Fields Management

        /// <summary>
        /// الحصول على الحقول الديناميكية لحقل رئيسي
        /// </summary>
        public async Task<List<FieldDto>> GetDynamicFieldsAsync(int parentFieldId)
        {
            try
            {
                var dynamicFields = await _dynamicFieldsRepository.GetDynamicFieldsByParentAsync(parentFieldId);

                var fieldDtos = new List<FieldDto>();

                foreach (var field in dynamicFields.OrderBy(f => f.SortOrder))
                {
                    var dto = new FieldDto
                    {
                        FieldId = field.FieldId,
                        SectionId = 0, // Dynamic fields don't belong directly to sections
                        FieldCode = field.FieldCode,
                        DisplayName = field.DisplayName,
                        FieldType = field.FieldType,
                        IsRequired = field.IsRequired,
                        Prompt = field.Prompt,
                        PlaceholderText = field.PlaceholderText,
                        HelpText = field.HelpText,
                        DefaultValue = field.DefaultValue,
                        IsDynamic = true,
                        ParentFieldId = field.ParentFieldId
                    };

                    // Parse JSON fields
                    if (!string.IsNullOrEmpty(field.ValidationRules))
                    {
                        try
                        {
                            dto.ValidationRules = field.ValidationRules;
                        }
                        catch (JsonException ex)
                        {
                            _logger.LogWarning(ex, "Error parsing validation rules for dynamic field {FieldId}", field.FieldId);
                        }
                    }

                    if (!string.IsNullOrEmpty(field.FieldOptions))
                    {
                        try
                        {
                            dto.FieldOptions = field.FieldOptions;
                        }
                        catch (JsonException ex)
                        {
                            _logger.LogWarning(ex, "Error parsing field options for dynamic field {FieldId}", field.FieldId);
                        }
                    }

                    fieldDtos.Add(dto);
                }

                return fieldDtos;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting dynamic fields for parent {ParentFieldId}", parentFieldId);
                throw;
            }
        }

        /// <summary>
        /// إنشاء حقول ديناميكية من نص الحقل الرئيسي
        /// </summary>
        public async Task<CreateDynamicFieldsResponse> CreateDynamicFieldsAsync(CreateDynamicFieldsRequest request)
        {
            try
            {
                _logger.LogInformation("Creating dynamic fields for parent field {ParentFieldId}", request.ParentFieldId);

                var response = new CreateDynamicFieldsResponse();

                // Get parent field information
                var parentField = await _templateService.GetFieldAsync(request.ParentFieldId,false);
                if (parentField == null)
                {
                    response.Success = false;
                    response.Message = "Parent field not found";
                    response.Errors.Add("الحقل الرئيسي غير موجود");
                    return response;
                }

                // Split field value into lines
                var lines = request.FieldValue.Split(new[] { request.Separator }, StringSplitOptions.None);

                if (request.RemoveEmptyLines)
                {
                    lines = lines.Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
                }

                if (request.TrimLines)
                {
                    lines = lines.Select(line => line.Trim()).ToArray();
                }

                if (!lines.Any())
                {
                    response.Success = false;
                    response.Message = "No valid lines found";
                    response.Errors.Add("لا توجد بيانات صالحة لإنشاء الحقول الديناميكية");
                    return response;
                }

                // Delete existing dynamic fields
                await _dynamicFieldsRepository.DeleteDynamicFieldsByParentAsync(request.ParentFieldId);

                // Create dynamic fields
                var sortOrder = 1;
                foreach (var line in lines)
                {
                    var dynamicField = new FieldDto
                    {
                        ParentFieldId = request.ParentFieldId,
                        FieldCode = $"{parentField.FieldCode}_dynamic_{sortOrder}",
                        DisplayName = line,
                        FieldType = parentField.FieldType,
                        IsRequired = false,
                        SortOrder = sortOrder,
                        Prompt = parentField.Prompt,
                        PlaceholderText = $"أدخل تفاصيل {line}",
                        HelpText = parentField.HelpText,
                        DefaultValue = parentField.DefaultValue,
                        ValidationRules = parentField.ValidationRules,
                        FieldOptions = parentField.FieldOptions,
                        DataProcessingTypeId = parentField.DataProcessingTypeId,
                        ContentTemplate = parentField.ContentTemplate,
                        ProcessingInstructions = parentField.ProcessingInstructions,
                        MinLength = parentField.MinLength,
                        MaxLength = parentField.MaxLength,
                        IsConditional = false,
                        ConditionalLogic = null,
                        CreatedAt = DateTime.UtcNow
                    };

                    var createdFieldId = await _dynamicFieldsRepository.CreateDynamicFieldAsync(dynamicField);
                    response.CreatedFieldIds.Add(createdFieldId);

                    sortOrder++;
                }

                response.Success = true;
                response.CreatedFieldsCount = response.CreatedFieldIds.Count;
                response.Message = $"تم إنشاء {response.CreatedFieldsCount} حقل ديناميكي بنجاح";

                _logger.LogInformation("Successfully created {Count} dynamic fields for parent {ParentFieldId}",
                    response.CreatedFieldsCount, request.ParentFieldId);

                return response;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating dynamic fields for parent {ParentFieldId}", request.ParentFieldId);

                return new CreateDynamicFieldsResponse
                {
                    Success = false,
                    Message = "Error creating dynamic fields",
                    Errors = new List<string> { "حدث خطأ في إنشاء الحقول الديناميكية" }
                };
            }
        }

        /// <summary>
        /// إعادة ترتيب الحقول الديناميكية
        /// </summary>
        public async Task<bool> ReorderDynamicFieldsAsync(int parentFieldId, List<int> fieldIds)
        {
            try
            {
                return await _dynamicFieldsRepository.ReorderDynamicFieldsAsync(parentFieldId, fieldIds);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reordering dynamic fields for parent {ParentFieldId}", parentFieldId);
                throw;
            }
        }

        /// <summary>
        /// حذف حقل ديناميكي
        /// </summary>
        public async Task<bool> DeleteDynamicFieldAsync(int dynamicFieldId)
        {
            try
            {
                return await _dynamicFieldsRepository.DeleteDynamicFieldAsync(dynamicFieldId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting dynamic field {FieldId}", dynamicFieldId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على إحصائيات الحقول الديناميكية لجلسة
        /// </summary>
        public async Task<DynamicFieldsStatistics> GetSessionDynamicFieldsStatisticsAsync(string sessionId)
        {
            try
            {
                var sessionDynamicFields = await _dynamicFieldsRepository.GetSessionDynamicFieldsAsync(sessionId);

                var statistics = new DynamicFieldsStatistics
                {
                    TotalDynamicFields = sessionDynamicFields.Count,
                    CompletedDynamicFields = 0, // This would need to be calculated based on collected data
                    PendingDynamicFields = sessionDynamicFields.Count,
                    ParentFieldsWithDynamicFields = sessionDynamicFields.GroupBy(f => f.ParentFieldId).Count(),
                    AverageFieldsPerParent = sessionDynamicFields.Any() ?
                        (decimal)sessionDynamicFields.Count / sessionDynamicFields.GroupBy(f => f.ParentFieldId).Count() : 0,
                    LastCreated = sessionDynamicFields.Any() ? sessionDynamicFields.Max(f => f.CreatedAt) : DateTime.MinValue,
                    LastUpdated = sessionDynamicFields.Any() ?
                        sessionDynamicFields.Max(f => f.UpdatedAt ?? f.CreatedAt) : DateTime.MinValue
                };

                return statistics;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting dynamic fields statistics for session {SessionId}", sessionId);
                throw;
            }
        }

        #endregion

        #region Wizard Document Builder

        /// <summary>
        /// Submit all field values for a section, mark it complete, and fire background AI processing.
        /// Returns the updated WizardStateDto so the client can re-render the rail.
        /// </summary>
        public async Task<WizardStateDto?> SubmitSectionAsync(
            string sessionId,
            string userId,
            int sectionId,
            Dictionary<int, string> fieldValues)
        {
            try
            {
                // Get the GeneratedDocuments row so we have its Id for the FK
                var document = await _generatedDocumentRepository.GetDocumentBySessionIdAsync(sessionId);
                if (document == null)
                {
                    _logger.LogWarning("SubmitSectionAsync — no GeneratedDocuments row for session {SessionId}", sessionId);
                    throw new InvalidOperationException("Document record not found for session.");
                }

                // 006: an agent draft re-saved with the same content keeps its agent source. The editor stores tables and
                // lists as JSON where the builder wrote Markdown, so the strings differ even when nothing was edited.
                var existingFields = await _generatedDocumentRepository.GetFieldsBySectionAsync(sessionId, sectionId);
                var unchangedAgentFieldIds = existingFields
                    .Where(f => f.ValueSource == FieldValueSources.Agent
                        && fieldValues.TryGetValue(f.FieldId, out var submitted)
                        && global::DocumentAiGenerator.Services.FieldContentComparer.AreEquivalent(f.FieldValue, submitted))
                    .Select(f => f.FieldId)
                    .ToHashSet();

                // Upsert all field values for the section
                var fieldIdMap = await _generatedDocumentRepository.SaveSectionFieldsAsync(
                    sessionId, sectionId, document.Id, fieldValues, unchangedAgentFieldIds);

                // Mark section complete and advance wizard position — single DB round trip
                var state = await _wizardStateService.CompleteSectionAndAdvanceAsync(sessionId, sectionId);

                // Fire-and-forget AI processing (fetch session info + saved fields in parallel)
                var session = await _sessionRepository.GetSessionAsync(sessionId, userId);
                // 006: conversation sessions refine content through the section chat. Background enrichment there would
                // rewrite drafted tables into shapes the editor and the Word export cannot read.
                if (session?.CreationMode != SessionCreationModes.Conversation)
                {
                    var savedFieldsResult = await _generatedDocumentRepository.GetFieldsBySectionAsync(sessionId, sectionId);
                    var savedFields = savedFieldsResult.Where(f => f.ValueSource != FieldValueSources.Agent).ToList();
                    _backgroundAiProcessor.ProcessSectionFieldsAsync(
                        sessionId, sectionId, savedFields, userId,
                        session?.ProjectName, null);
                }

                return state;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error submitting section {SectionId} for session {SessionId}", sectionId, sessionId);
                throw;
            }
        }

        /// <summary>
        /// Return all fields for a section merged with any already-saved values.
        /// Used when navigating to a section (both first-visit and returning).
        /// </summary>
        public async Task<SectionFieldsDto> GetSectionFieldsAsync(string sessionId, int sectionId)
        {
            try
            {
                // Get full section metadata including field definitions
                var section = await _templateService.GetSectionWithFieldsAsync(sectionId);
                if (section == null)
                {
                    throw new InvalidOperationException($"Section {sectionId} not found.");
                }

                // Get any already-saved values for this session + section
                var savedFields = (await _generatedDocumentRepository.GetFieldsBySectionAsync(sessionId, sectionId))
                    .ToDictionary(f => f.FieldId);

                // Wizard state for the section's current status
                var wizardState = await _wizardStateService.GetWizardStateAsync(sessionId);
                var sectionState = wizardState?.Sections.FirstOrDefault(s => s.SectionId == sectionId);

                var fieldWithValues = section.Fields.OrderBy(f => f.SortOrder).Select(f =>
                {
                    var saved = savedFields.GetValueOrDefault(f.FieldId);
                    return new FieldWithValueDto
                    {
                        FieldId = f.FieldId,
                        SectionId = f.SectionId,
                        FieldCode = f.FieldCode,
                        DisplayName = f.DisplayName,
                        FieldType = f.FieldType,
                        IsRequired = f.IsRequired,
                        SortOrder = f.SortOrder,
                        Prompt = f.Prompt,
                        EnhancedPrompt = f.EnhancedPrompt,
                        ExampleOutput = f.ExampleOutput,
                        OutputFormat = f.OutputFormat,
                        PlaceholderText = f.PlaceholderText,
                        HelpText = f.HelpText,
                        DefaultValue = f.DefaultValue,
                        ValidationRules = f.ValidationRules,
                        FieldOptions = f.FieldOptions,
                        DataProcessingTypeId = f.DataProcessingTypeId,
                        ContentTemplate = f.ContentTemplate,
                        MinLength = f.MinLength,
                        MaxLength = f.MaxLength,
                        IncludeDynamicFields = f.IncludeDynamicFields,
                        // Saved state
                        GeneratedFieldId = saved?.GeneratedFieldId ?? 0,
                        CurrentValue = saved?.FieldValue,
                        AiEnhancedValue = saved?.AiEnhancedValue is { } aev ? GeneratedDocumentRepository.SanitizeEnhancedValue(aev) : null,
                        AiProcessingStatus = saved?.AiProcessingStatus ?? 0,
                        AiContradictions = saved?.AiContradictions,
                        AiSuggestions = saved?.AiSuggestions
                    };
                }).ToList();

                // Load DynamicFields for fields that have IncludeDynamicFields=true
                foreach (var field in fieldWithValues.Where(f => f.IncludeDynamicFields))
                {
                    var dynamicFields = await _dynamicFieldsRepository.GetDynamicFieldsByParentAsync(field.FieldId);
                    if (dynamicFields.Any())
                    {
                        field.DynamicFields = dynamicFields;
                        _logger.LogDebug("Loaded {Count} dynamic fields for parent field {FieldId}", dynamicFields.Count, field.FieldId);
                    }
                }

                return new SectionFieldsDto
                {
                    SectionId = sectionId,
                    SectionName = section.DisplayName,
                    SectionCode = section.Code ?? string.Empty,
                    Status = sectionState?.Status ?? "not_started",
                    Fields = fieldWithValues
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting section fields for section {SectionId}, session {SessionId}", sectionId, sessionId);
                throw;
            }
        }

        /// <summary>
        /// Assemble a live preview document from all saved fields in the session.
        /// </summary>
        public async Task<PreviewDocumentDto> GetPreviewDocumentAsync(string sessionId)
        {
            try
            {
                return await _generatedDocumentService.GetPreviewDocumentAsync(sessionId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error assembling preview for session {SessionId}", sessionId);
                throw;
            }
        }

        /// <summary>
        /// Update a single field value, reset its AI status, and trigger re-processing.
        /// </summary>
        public async Task<bool> UpdateFieldAsync(string sessionId, string userId, int generatedFieldId, string newValue)
        {
            try
            {
                var updated = await _generatedDocumentRepository.UpdateFieldValueAsync(generatedFieldId, newValue);
                if (!updated) return false;

                // Re-fetch to get the full DTO needed by BackgroundAiProcessor
                // Use GetFieldsBySectionAsync scoped by the saved SectionId
                // We fire-and-forget a single-field processing by wrapping in a one-element list
                // The processor will only call n8n for fields with DataProcessingTypeId == 2
                // so we need to fetch that field to know its DataProcessingTypeId
                var fieldRow = await _generatedDocumentRepository.GetGeneratedFieldByIdAsync(generatedFieldId);
                if (fieldRow != null && fieldRow.DataProcessingTypeId == 2)
                {
                    _backgroundAiProcessor.ProcessSectionFieldsAsync(
                        sessionId, fieldRow.SectionId ?? 0,
                        new List<GeneratedDocumentFieldDto> { fieldRow },
                        userId);
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating field {GeneratedFieldId} for session {SessionId}", generatedFieldId, sessionId);
                throw;
            }
        }

        #endregion

        #region Bookmarks

        /// <summary>
        /// الحصول على العلامات المرجعية للمستخدم
        /// </summary>
        public async Task<List<Bookmark>> GetUserBookmarksAsync(string userId)
        {
            try
            {
                return await _bookmarkRepository.GetUserBookmarksAsync(userId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving bookmarks for user {UserId}", userId);
                throw;
            }
        }

        /// <summary>
        /// إنشاء علامة مرجعية جديدة
        /// </summary>
        public async Task<Bookmark> CreateBookmarkAsync(string userId, string sessionId, string title, string description)
        {
            try
            {
                // التحقق من وجود الجلسة
                var session = await _sessionRepository.GetSessionAsync(sessionId, userId);
                if (session == null)
                {
                    throw new UnauthorizedAccessException($"User {userId} does not own session {sessionId}");
                }

                return await _bookmarkRepository.CreateDocumentBookmarkAsync(userId, sessionId, title, description);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating bookmark for user {UserId}", userId);
                throw;
            }
        }

        /// <summary>
        /// حذف علامة مرجعية
        /// </summary>
        public async Task<bool> DeleteBookmarkAsync(int bookmarkId, string userId)
        {
            try
            {
                return await _bookmarkRepository.DeleteBookmarkAsync(bookmarkId, userId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting bookmark {BookmarkId} for user {UserId}", bookmarkId, userId);
                throw;
            }
        }

        #endregion
    }
}