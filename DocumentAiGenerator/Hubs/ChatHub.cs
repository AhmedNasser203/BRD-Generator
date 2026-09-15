// Hubs/ChatHub.cs - Updated with Dynamic Fields Support
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using DocumentAiGenerator.Services;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;

namespace DocumentAiGenerator.Hubs;

[Authorize]
public class ChatHub : Hub
{
    private readonly ChatService _chatService;
    private readonly WizardStateService _wizardStateService;
    private readonly ILogger<ChatHub> _logger;

    public ChatHub(ChatService chatService, WizardStateService wizardStateService, ILogger<ChatHub> logger)
    {
        _chatService = chatService;
        _wizardStateService = wizardStateService;
        _logger = logger;
    }

    private string GetCurrentUserId()
    {
        var userId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrEmpty(userId))
        {
            _logger.LogWarning("No authenticated user found, using ConnectionId as fallback");
            return Context.ConnectionId;
        }

        return userId;
    }

    private string GetUserName()
    {
        return Context.User?.FindFirst(ClaimTypes.Name)?.Value ?? "Unknown User";
    }

    public override async Task OnConnectedAsync()
    {
        try
        {
            var userId = GetCurrentUserId();
            var userName = GetUserName();

            _logger.LogInformation("User {UserName} ({UserId}) connected to Document Generator Hub", userName, userId);

            await Groups.AddToGroupAsync(Context.ConnectionId, $"user_{userId}");

            // Send initial data
            await SendTemplates();
            await SendUserSessions();
            await SendUserBookmarks();

            await base.OnConnectedAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during connection for user {ConnectionId}", Context.ConnectionId);
            await Clients.Caller.SendAsync("Error", "فشل في الاتصال بالخادم");
        }
    }

    public async Task LoadTemplates()
    {
        try
        {
            await SendTemplates();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading document types for user {UserId}", GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في تحميل أنواع الوثائق");
        }
    }

    public async Task GetSections(int templateId)
    {
        try
        {
            var sections = await _chatService.GetSectionsAsync(templateId);
            await Clients.Caller.SendAsync("SectionsReceived", new { TemplateId = templateId, Sections = sections });

            _logger.LogInformation("Document sections sent for type {TemplateId} to user {UserId}", templateId, GetCurrentUserId());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting document sections for type {TemplateId} and user {UserId}", templateId, GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في تحميل قوالب الوثائق");
        }
    }

    public async Task StartSession(int templateId, List<int> selectedSectionIds, string projectName)
    {
        try
        {
            var userId = GetCurrentUserId();
            var sessionId = Guid.NewGuid().ToString();

            var request = new StartSessionRequest
            {
                TemplateId = templateId,
                SelectedSectionIds = selectedSectionIds,
                ProjectName = projectName
            };

            var session = await _chatService.StartDynamicSessionAsync(sessionId, userId, request);

            if (session != null)
            {
                await Clients.Caller.SendAsync("SessionStarted", session);

                var progress = await _chatService.GetSessionProgressAsync(sessionId, userId);
                await Clients.Caller.SendAsync("SessionProgress", progress);

                // Send initial wizard state so the client can render the section rail
                var wizardState = await _wizardStateService.GetWizardStateAsync(sessionId);
                if (wizardState != null)
                    await Clients.Caller.SendAsync("WizardStateUpdated", wizardState);

                _logger.LogInformation("Document session started for user {UserId}, session {SessionId}", userId, sessionId);
            }
            else
            {
                await Clients.Caller.SendAsync("Error", "فشل في بدء جلسة إنشاء الوثيقة");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error starting document session for user {UserId}", GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في بدء جلسة إنشاء الوثيقة");
        }
    }

    /// <summary>
    /// معالجة حقل في الوثيقة (عادي أو ديناميكي)
    /// </summary>
    public async Task ProcessDocumentField(string sessionId, int fieldId, object fieldValue,bool isInDynamicFieldsMode)
    {
        try
        {
                var userId = GetCurrentUserId();

            var request = new ProcessFieldRequest
            {
                SessionId = sessionId,
                FieldId = fieldId,
                FieldValue = fieldValue,
                IsInDynamicFieldsMode = isInDynamicFieldsMode
            };

            var progress = await _chatService.ProcessDynamicFieldAsync(userId, request);

            if (progress != null)
            {
                await Clients.Caller.SendAsync("SessionProgress", progress);

                // إرسال معلومات إضافية للحقول الديناميكية
                if (progress.DynamicFieldsProgress != null)
                {
                    await Clients.Caller.SendAsync("DynamicFieldsProgress", progress.DynamicFieldsProgress);
                }

                if (progress.Status == ProgressStatus.Completed)
                {
                    await Clients.Caller.SendAsync("SessionCompleted", progress);
                }

                _logger.LogInformation("Document field processed for user {UserId}, field {FieldId}", userId, fieldId);
            }
        }
        catch (ValidationException vex)
        {
            await Clients.Caller.SendAsync("DocumentFieldValidationError", vex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing document field {FieldId} for user {UserId}", fieldId, GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في معالجة البيانات");
        }
    }

    /// <summary>
    /// تخطي حقل ديناميكي
    /// </summary>
    public async Task SkipDynamicField(string sessionId, int dynamicFieldId)
    {
        try
        {
            var userId = GetCurrentUserId();

            // معالجة الحقل بقيمة فارغة
            var request = new ProcessFieldRequest
            {
                SessionId = sessionId,
                FieldId = dynamicFieldId,
                FieldValue = ""
            };

            var progress = await _chatService.ProcessDynamicFieldAsync(userId, request);

            if (progress != null)
            {
                await Clients.Caller.SendAsync("SessionProgress", progress);

                if (progress.DynamicFieldsProgress != null)
                {
                    await Clients.Caller.SendAsync("DynamicFieldsProgress", progress.DynamicFieldsProgress);
                }

                _logger.LogInformation("Dynamic field {FieldId} skipped for user {UserId}", dynamicFieldId, userId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error skipping dynamic field {FieldId} for user {UserId}", dynamicFieldId, GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في تخطي الحقل");
        }
    }

    /// <summary>
    /// الحصول على قائمة الحقول الديناميكية لحقل رئيسي
    /// </summary>
    public async Task GetDynamicFields(int parentFieldId)
    {
        try
        {
            var dynamicFields = await _chatService.GetDynamicFieldsAsync(parentFieldId);
            await Clients.Caller.SendAsync("DynamicFieldsReceived", new
            {
                ParentFieldId = parentFieldId,
                DynamicFields = dynamicFields
            });

            _logger.LogInformation("Dynamic fields sent for parent field {ParentFieldId} to user {UserId}",
                parentFieldId, GetCurrentUserId());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting dynamic fields for parent {ParentFieldId} and user {UserId}",
                parentFieldId, GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في تحميل الحقول الديناميكية");
        }
    }

    /// <summary>
    /// إعادة تنظيم الحقول الديناميكية
    /// </summary>
    public async Task ReorderDynamicFields(int parentFieldId, List<int> fieldIds)
    {
        try
        {
            var userId = GetCurrentUserId();
            var success = await _chatService.ReorderDynamicFieldsAsync(parentFieldId, fieldIds);

            if (success)
            {
                await Clients.Caller.SendAsync("DynamicFieldsReordered", new
                {
                    ParentFieldId = parentFieldId,
                    NewOrder = fieldIds
                });

                _logger.LogInformation("Dynamic fields reordered for parent {ParentFieldId} by user {UserId}",
                    parentFieldId, userId);
            }
            else
            {
                await Clients.Caller.SendAsync("Error", "فشل في إعادة ترتيب الحقول الديناميكية");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reordering dynamic fields for parent {ParentFieldId} and user {UserId}",
                parentFieldId, GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في إعادة ترتيب الحقول الديناميكية");
        }
    }

    public async Task GenerateDocument(string sessionId, string format = "markdown")
    {
        try
        {
            var userId = GetCurrentUserId();

            var request = new GenerateDocumentRequest
            {
                SessionId = sessionId,
                Format = format
            };

            GeneratedDocument document = await _chatService.GenerateDynamicDocumentAsync(sessionId, userId, request);

            var result = new DocumentGenerationResult
            {
                DocumentId = document.Id,
                Content = document.Content,
                Format = format,
                GeneratedAt = DateTime.UtcNow,
                DownloadUrl = $"/api/documents/{document.Id}/download"
            };

            await Clients.Caller.SendAsync("DocumentGenerated", result);

            _logger.LogInformation("Document generated for user {UserId}, session {SessionId}, document {DocumentId}",
                userId, sessionId, document.Id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating document for session {SessionId} and user {UserId}", sessionId, GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في توليد الوثيقة");
        }
    }

    public async Task ContinueSession(string sessionId)
    {
        try
        {
            var userId = GetCurrentUserId();

            var session = await _chatService.GetSessionAsync(sessionId, userId);
            if (session == null)
            {
                await Clients.Caller.SendAsync("Error", "الجلسة غير موجودة");
                return;
            }

            await Clients.Caller.SendAsync("SessionContinued", session);

            var progress = await _chatService.GetSessionProgressAsync(sessionId, userId);
            await Clients.Caller.SendAsync("SessionProgress", progress);

            // إرسال معلومات الحقول الديناميكية إذا كانت متوفرة
            if (progress.DynamicFieldsProgress != null)
            {
                await Clients.Caller.SendAsync("DynamicFieldsProgress", progress.DynamicFieldsProgress);
            }

            await Clients.Caller.SendAsync("ActiveSessionSet", sessionId);

            // T036: send wizard state if this session has one (new wizard flow)
            // For legacy sessions without WizardState, this is a no-op
            var wizardState = await _wizardStateService.GetWizardStateAsync(sessionId);
            if (wizardState != null)
                await Clients.Caller.SendAsync("WizardStateUpdated", wizardState);

            _logger.LogInformation("User {UserId} continued session {SessionId}", userId, sessionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error continuing session {SessionId} for user {UserId}", sessionId, GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في متابعة الجلسة");
        }
    }

    public async Task RenameSession(string sessionId, string newTitle)
    {
        try
        {
            var userId = GetCurrentUserId();

            if (string.IsNullOrWhiteSpace(newTitle))
            {
                await Clients.Caller.SendAsync("Error", "عنوان الجلسة لا يمكن أن يكون فارغاً");
                return;
            }

            var success = await _chatService.UpdateSessionTitleAsync(sessionId, userId, newTitle);

            if (success)
            {
                await Clients.Caller.SendAsync("SessionRenamed", new { SessionId = sessionId, Title = newTitle });
                _logger.LogInformation("Document session {SessionId} renamed to '{Title}' by user {UserId}", sessionId, newTitle, userId);
            }
            else
            {
                await Clients.Caller.SendAsync("Error", "لا يمكن إعادة تسمية هذه الجلسة");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error renaming document session {SessionId} for user {UserId}", sessionId, GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في إعادة تسمية الجلسة");
        }
    }

    public async Task DeleteSession(string sessionId)
    {
        try
        {
            var userId = GetCurrentUserId();
            var success = await _chatService.DeleteSessionAsync(sessionId, userId);

            if (success)
            {
                await Clients.Caller.SendAsync("SessionDeleted", sessionId);
                _logger.LogInformation("Document session {SessionId} deleted by user {UserId}", sessionId, userId);
            }
            else
            {
                await Clients.Caller.SendAsync("Error", "لا يمكن حذف هذه الجلسة");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting document session {SessionId} for user {UserId}", sessionId, GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في حذف الجلسة");
        }
    }

    public async Task CreateBookmark(string sessionId, string title, string description)
    {
        try
        {
            var userId = GetCurrentUserId();

            if (string.IsNullOrWhiteSpace(title))
            {
                await Clients.Caller.SendAsync("Error", "عنوان العلامة المرجعية مطلوب");
                return;
            }

            var bookmark = await _chatService.CreateBookmarkAsync(userId, sessionId, title, description ?? "");

            await Clients.Caller.SendAsync("BookmarkCreated", bookmark);
            await SendUserBookmarks();

            _logger.LogInformation("Bookmark created for session {SessionId} by user {UserId}", sessionId, userId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating bookmark for session {SessionId} and user {UserId}", sessionId, GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في إنشاء العلامة المرجعية");
        }
    }

    public async Task DeleteBookmark(int bookmarkId)
    {
        try
        {
            var userId = GetCurrentUserId();
            var success = await _chatService.DeleteBookmarkAsync(bookmarkId, userId);

            if (success)
            {
                await Clients.Caller.SendAsync("BookmarkDeleted", bookmarkId);
                await SendUserBookmarks();

                _logger.LogInformation("Bookmark {BookmarkId} deleted by user {UserId}", bookmarkId, userId);
            }
            else
            {
                await Clients.Caller.SendAsync("Error", "لا يمكن حذف هذه العلامة المرجعية");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting bookmark {BookmarkId} for user {UserId}", bookmarkId, GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في حذف العلامة المرجعية");
        }
    }

    // ── Wizard Document Builder (002) ─────────────────────────────────────────

    /// <summary>
    /// Submit all field values for a section, advance wizard state, trigger background AI.
    /// Client sends fieldValuesJson as a JSON-serialized Dictionary&lt;int, string&gt;.
    /// </summary>
    public async Task SubmitSection(string sessionId, int sectionId, string fieldValuesJson)
    {
        try
        {
            var userId = GetCurrentUserId();
            var fieldValues = System.Text.Json.JsonSerializer.Deserialize<Dictionary<int, string>>(fieldValuesJson)
                              ?? new Dictionary<int, string>();

            var updatedState = await _chatService.SubmitSectionAsync(sessionId, userId, sectionId, fieldValues);
            await Clients.Caller.SendAsync("WizardStateUpdated", updatedState);

            // Proactively push the next section's fields so the client avoids a second round trip
            if (updatedState != null && updatedState.CurrentSectionIndex < updatedState.Sections.Count)
            {
                var nextSection = updatedState.Sections[updatedState.CurrentSectionIndex];
                var nextSectionFields = await _chatService.GetSectionFieldsAsync(sessionId, nextSection.SectionId);
                await Clients.Caller.SendAsync("SectionFieldsReceived", nextSectionFields);
            }

            _logger.LogInformation("Section {SectionId} submitted for session {SessionId} by user {UserId}", sectionId, sessionId, userId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error submitting section {SectionId} for session {SessionId}", sectionId, sessionId);
            await Clients.Caller.SendAsync("Error", "حدث خطأ في حفظ بيانات القسم");
        }
    }

    /// <summary>
    /// Load all fields for a section (template definitions + any saved values).
    /// Client uses the returned SectionFieldsDto to render the input form or read-only view.
    /// </summary>
    public async Task GetSectionFields(string sessionId, int sectionId)
    {
        try
        {
            var sectionFields = await _chatService.GetSectionFieldsAsync(sessionId, sectionId);
            await Clients.Caller.SendAsync("SectionFieldsReceived", sectionFields);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting fields for section {SectionId}, session {SessionId}", sectionId, sessionId);
            await Clients.Caller.SendAsync("Error", "حدث خطأ في تحميل حقول القسم");
        }
    }

    /// <summary>
    /// Return the current wizard state (section statuses, current index, active tab).
    /// Used on session resume or page refresh.
    /// </summary>
    public async Task GetWizardState(string sessionId)
    {
        try
        {
            var state = await _wizardStateService.GetWizardStateAsync(sessionId);
            await Clients.Caller.SendAsync("WizardStateUpdated", state);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting wizard state for session {SessionId}", sessionId);
            await Clients.Caller.SendAsync("Error", "حدث خطأ في تحميل حالة معالج الوثيقة");
        }
    }

    /// <summary>
    /// Assemble the current live preview of the document and push it to the caller.
    /// Client event: PreviewDocumentReady with PreviewDocumentDto.
    /// </summary>
    public async Task GetPreviewDocument(string sessionId)
    {
        try
        {
            var preview = await _chatService.GetPreviewDocumentAsync(sessionId);
            await Clients.Caller.SendAsync("PreviewDocumentReady", preview);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting preview document for session {SessionId}", sessionId);
            await Clients.Caller.SendAsync("Error", "حدث خطأ في تحميل المعاينة");
        }
    }

    /// <summary>
    /// Update a single field value and trigger AI re-processing for that field.
    /// Used by inline field editing (US3).
    /// </summary>
    public async Task UpdateField(string sessionId, int generatedFieldId, string newValue)
    {
        try
        {
            var userId = GetCurrentUserId();
            var success = await _chatService.UpdateFieldAsync(sessionId, userId, generatedFieldId, newValue);
            if (!success)
                await Clients.Caller.SendAsync("Error", "لم يتم العثور على الحقل المطلوب تعديله");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating field {GeneratedFieldId} for session {SessionId}", generatedFieldId, sessionId);
            await Clients.Caller.SendAsync("Error", "حدث خطأ في تعديل الحقل");
        }
    }

    /// <summary>
    /// Get the review summary (section statuses, AI counts, word count) for the Review & Finalize screen.
    /// </summary>
    public async Task GetReviewSummary(string sessionId)
    {
        try
        {
            var session = await _chatService.GetSessionAsync(sessionId, GetCurrentUserId());
            var summary = await _wizardStateService.GetReviewSummaryAsync(sessionId, session?.ProjectName ?? string.Empty);
            await Clients.Caller.SendAsync("ReviewSummaryReady", summary);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting review summary for session {SessionId}", sessionId);
            await Clients.Caller.SendAsync("Error", "حدث خطأ في تحميل ملخص المراجعة");
        }
    }

    // Helper methods
    private async Task SendTemplates()
    {
        try
        {
            var templates = await _chatService.GetActiveTemplatesAsync();
            await Clients.Caller.SendAsync("TemplatesReceived", templates);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending document types to user {UserId}", GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في تحميل أنواع الوثائق");
        }
    }

    private async Task SendUserSessions()
    {
        try
        {
            var userId = GetCurrentUserId();
            var sessions = await _chatService.GetUserSessionsAsync(userId);

            var now = DateTime.UtcNow;
            var today = now.Date;
            var weekAgo = today.AddDays(-7);
            var yearAgo = today.AddYears(-1);

            var groupedSessions = new
            {
                today = sessions.Where(s => s.CreatedAt.Date == today).ToList(),
                previous7Days = sessions.Where(s => s.CreatedAt.Date < today && s.CreatedAt.Date >= weekAgo).ToList(),
                withinAYear = sessions.Where(s => s.CreatedAt.Date < weekAgo && s.CreatedAt.Date >= yearAgo).ToList()
            };

            await Clients.Caller.SendAsync("SessionsReceived", groupedSessions);
            _logger.LogInformation("Document sessions sent for user {UserId}", userId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending document sessions for user {UserId}", GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في تحميل قائمة الجلسات");
        }
    }

    private async Task SendUserBookmarks()
    {
        try
        {
            var userId = GetCurrentUserId();
            var bookmarks = await _chatService.GetUserBookmarksAsync(userId);
            await Clients.Caller.SendAsync("BookmarksReceived", bookmarks);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending bookmarks for user {UserId}", GetCurrentUserId());
            await Clients.Caller.SendAsync("Error", "حدث خطأ في تحميل قائمة العلامات المرجعية");
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        try
        {
            var userId = GetCurrentUserId();
            var userName = GetUserName();

            _logger.LogInformation("User {UserName} ({UserId}) disconnected from Document Generator Hub", userName, userId);

            if (exception != null)
            {
                _logger.LogError(exception, "User {UserName} ({UserId}) disconnected with error", userName, userId);
            }

            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"user_{userId}");
            await base.OnDisconnectedAsync(exception);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during disconnection for connection {ConnectionId}", Context.ConnectionId);
        }
    }

    // ── US4: Version History Events ──────────────────────────────────────────

    /// <summary>
    /// Called after successful version creation (T051).
    /// </summary>
    public async Task SendVersionCreated(string sessionId, int versionNumber, decimal? qualityScore)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("VersionCreated", new
            {
                SessionId = sessionId,
                VersionNumber = versionNumber,
                QualityScore = qualityScore
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending VersionCreated for session {SessionId}", sessionId);
        }
    }

    // ── US5: Quality Dashboard Events ────────────────────────────────────────

    /// <summary>
    /// Emitted when a quality review starts (T059).
    /// </summary>
    public async Task SendReviewStarted(string sessionId)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("ReviewStarted", new
            {
                SessionId = sessionId,
                StartedAt = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending ReviewStarted for session {SessionId}", sessionId);
        }
    }

    /// <summary>
    /// Emitted when a quality review completes (T059).
    /// </summary>
    public async Task SendReviewCompleted(string sessionId, decimal overallScore)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("ReviewCompleted", new
            {
                SessionId = sessionId,
                OverallScore = overallScore,
                CompletedAt = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending ReviewCompleted for session {SessionId}", sessionId);
        }
    }

    // ── US1: Context-Aware AI Events ─────────────────────────────────────────

    /// <summary>
    /// Called by DynamicDocumentGenerator after field processing completes with
    /// contradiction/suggestion data (T025).
    /// </summary>
    public async Task SendSuggestionsReady(
        string sessionId,
        string fieldCode,
        IEnumerable<Models.ContradictionDto> contradictions,
        IEnumerable<string> suggestions)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("SuggestionsReady", new
            {
                SessionId = sessionId,
                FieldCode = fieldCode,
                Contradictions = contradictions,
                Suggestions = suggestions
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending SuggestionsReady for session {SessionId}", sessionId);
        }
    }

    // ── Describe & Generate ────────────────────────────────────────────

    /// <summary>
    /// Re-run AI enhancement on a single field, optionally with a BA feedback note.
    /// Sends FieldProcessingComplete or FieldProcessingFailed when done.
    /// </summary>
    public async Task RegenerateField(string sessionId, int generatedFieldId, string? baNote = null)
    {
        try
        {
            var userId = GetCurrentUserId();

            var docRepo = Context.GetHttpContext()?.RequestServices
                .GetService<GeneratedDocumentRepository>();
            var n8nService = Context.GetHttpContext()?.RequestServices
                .GetService<N8nService>();
            var backgroundProcessor = Context.GetHttpContext()?.RequestServices
                .GetService<BackgroundAiProcessor>();

            if (docRepo == null || n8nService == null || backgroundProcessor == null)
            {
                await Clients.Caller.SendAsync("FieldRegenerationFailed", new
                {
                    generatedFieldId,
                    error = "خطأ في تهيئة الخدمة"
                });
                return;
            }

            // Load the field with full metadata
            var field = await docRepo.GetGeneratedFieldWithMetadataAsync(generatedFieldId);
            if (field == null)
            {
                await Clients.Caller.SendAsync("FieldRegenerationFailed", new
                {
                    generatedFieldId,
                    error = "الحقل غير موجود"
                });
                return;
            }

            // If BA provided a note, prepend it to the field prompt
            if (!string.IsNullOrWhiteSpace(baNote))
                field.Prompt = $"ملاحظة المحلل: {baNote}\n\n{field.Prompt}";

            // Mark as processing
            await docRepo.UpdateFieldAiStatusAsync(generatedFieldId, 1);
            await Clients.Group($"user_{userId}").SendAsync("FieldRegenerationStarted", new
            {
                generatedFieldId,
                sessionId
            });

            // Get session context for AI
            var session = await _chatService.GetSessionBySessionIdAsync(sessionId);
            var projectName = session?.ProjectName ?? sessionId;
            var documentType = "وثيقة متطلبات الأعمال";

            // Build context fields (same-section peers)
            var sectionFields = field.SectionId.HasValue
                ? await docRepo.GetSectionFieldsWithMetadataAsync(sessionId, field.SectionId.Value)
                : new List<GeneratedDocumentFieldDto>();

            var previousFields = sectionFields
                .Where(f => f.GeneratedFieldId != generatedFieldId)
                .Select(f => new ContextField
                {
                    SectionName = f.SectionName ?? "",
                    FieldDisplayName = f.DisplayName,
                    FieldValue = f.FieldValue,
                    AiEnhancedValue = f.AiEnhancedValue ?? "",
                    IsSameSection = true
                })
                .ToList();

            var result = await n8nService.ProcessDocumentFieldWithContextAsync(
                field, previousFields, projectName, documentType);

            if (result.Success && !string.IsNullOrWhiteSpace(result.EnhancedValue))
            {
                var camel = new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase };
                string? contradictionsJson = result.Contradictions?.Count > 0
                    ? System.Text.Json.JsonSerializer.Serialize(result.Contradictions, camel) : null;
                string? suggestionsJson = result.Suggestions?.Count > 0
                    ? System.Text.Json.JsonSerializer.Serialize(result.Suggestions, camel) : null;

                await docRepo.UpdateFieldAiResultAsync(
                    generatedFieldId, result.EnhancedValue, 2, DateTime.UtcNow,
                    contradictionsJson, suggestionsJson);

                await Clients.Group($"user_{userId}").SendAsync("FieldProcessingComplete", new
                {
                    sessionId,
                    fieldId = field.FieldId,
                    sectionId = field.SectionId,
                    enhancedValue = result.EnhancedValue,
                    contradictions = result.Contradictions,
                    suggestions = result.Suggestions,
                    regenerated = true
                });
            }
            else
            {
                await docRepo.UpdateFieldAiStatusAsync(generatedFieldId, 3);
                await Clients.Caller.SendAsync("FieldRegenerationFailed", new
                {
                    generatedFieldId,
                    error = result.ErrorMessage ?? "فشل التوليد"
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in RegenerateField for GeneratedField {GeneratedFieldId}", generatedFieldId);
            await Clients.Caller.SendAsync("FieldRegenerationFailed", new
            {
                generatedFieldId,
                error = $"خطأ غير متوقع: {ex.Message}"
            });
        }
    }

    // ── US3: Process Builder Events ─────────────────────────────────────────

    /// <summary>
    /// Sent when AI enhancement starts for a process field (title, description, or flow diagram).
    /// </summary>
    public async Task SendProcessAiEnhancing(int processId, string fieldName)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("ProcessAiEnhancing", new
            {
                processId,
                fieldName,
                status = "processing"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending ProcessAiEnhancing for process {ProcessId}", processId);
        }
    }

    /// <summary>
    /// Sent when AI enhancement completes for a process field.
    /// </summary>
    public async Task SendProcessAiEnhanced(int processId, string fieldName, string enhancedValue)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("ProcessAiEnhanced", new
            {
                processId,
                fieldName,
                enhancedValue,
                status = "completed"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending ProcessAiEnhanced for process {ProcessId}", processId);
        }
    }

    /// <summary>
    /// Sent when AI starts generating a complete activity.
    /// </summary>
    public async Task SendActivityGenerating(int processId, string activityCode)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("ActivityGenerating", new
            {
                processId,
                activityCode,
                status = "processing"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending ActivityGenerating for process {ProcessId}", processId);
        }
    }

    /// <summary>
    /// Sent when AI completes generating a full activity with rules, fields, and messages.
    /// </summary>
    public async Task SendActivityGenerated(int processId, int activityId, string activityCode, int businessRulesCount, int screenFieldsCount, int systemMessagesCount)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("ActivityGenerated", new
            {
                processId,
                activityId,
                activityCode,
                businessRulesCount,
                screenFieldsCount,
                systemMessagesCount,
                status = "completed"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending ActivityGenerated for process {ProcessId}", processId);
        }
    }

    /// <summary>
    /// Sent when AI activity generation fails.
    /// </summary>
    public async Task SendActivityGenerationFailed(int processId, string activityCode, string error, bool retryAvailable)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("ActivityGenerationFailed", new
            {
                processId,
                activityCode,
                error,
                retryAvailable
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending ActivityGenerationFailed for process {ProcessId}", processId);
        }
    }

    /// <summary>
    /// Sent when AI starts generating a flow diagram.
    /// </summary>
    public async Task SendFlowDiagramGenerating(int processId)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("FlowDiagramGenerating", new
            {
                processId,
                status = "processing"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending FlowDiagramGenerating for process {ProcessId}", processId);
        }
    }

    /// <summary>
    /// Sent when AI completes generating a flow diagram.
    /// </summary>
    public async Task SendFlowDiagramGenerated(int processId, string mermaidCode, bool isValid)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("FlowDiagramGenerated", new
            {
                processId,
                mermaidCode,
                isValid,
                status = "completed"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending FlowDiagramGenerated for process {ProcessId}", processId);
        }
    }

    // ── US6: Quality Audit Events ───────────────────────────────────────────

    /// <summary>
    /// Sent when quality audit starts.
    /// </summary>
    public async Task SendAuditStarted(string documentInstanceId, string auditId)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("AuditStarted", new
            {
                documentInstanceId,
                auditId,
                status = "processing"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending AuditStarted for document {DocumentInstanceId}", documentInstanceId);
        }
    }

    /// <summary>
    /// Sent periodically during audit processing.
    /// </summary>
    public async Task SendAuditProgress(string documentInstanceId, string phase, int progressPercent, int issuesFoundSoFar)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("AuditProgress", new
            {
                documentInstanceId,
                phase,
                progressPercent,
                issuesFoundSoFar
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending AuditProgress for document {DocumentInstanceId}", documentInstanceId);
        }
    }

    /// <summary>
    /// Sent when quality audit completes.
    /// </summary>
    public async Task SendAuditCompleted(string documentInstanceId, int overallScore, Dictionary<string, int> issueSummary)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("AuditCompleted", new
            {
                documentInstanceId,
                overallScore,
                issueSummary,
                status = "completed"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending AuditCompleted for document {DocumentInstanceId}", documentInstanceId);
        }
    }

    // ── US5: Import Events ─────────────────────────────────────────────────

    /// <summary>
    /// Sent periodically during document import.
    /// </summary>
    public async Task SendImportProgress(string documentInstanceId, string phase, int progressPercent, int sectionsFound, int processesFound)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("ImportProgress", new
            {
                documentInstanceId,
                phase,
                progressPercent,
                sectionsFound,
                processesFound
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending ImportProgress for document {DocumentInstanceId}", documentInstanceId);
        }
    }

    /// <summary>
    /// Sent when document import completes.
    /// </summary>
    public async Task SendImportCompleted(string documentInstanceId, int sectionsImported, int processesImported, int activitiesImported, int flaggedForReview)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("ImportCompleted", new
            {
                documentInstanceId,
                status = "completed",
                summary = new
                {
                    sectionsImported,
                    processesImported,
                    activitiesImported,
                    flaggedForReview
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending ImportCompleted for document {DocumentInstanceId}", documentInstanceId);
        }
    }

    /// <summary>
    /// Sent when document import fails.
    /// </summary>
    public async Task SendImportFailed(string documentInstanceId, string error)
    {
        try
        {
            var userId = GetCurrentUserId();
            await Clients.Group($"user_{userId}").SendAsync("ImportFailed", new
            {
                documentInstanceId,
                error,
                status = "failed"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending ImportFailed for document {DocumentInstanceId}", documentInstanceId);
        }
    }
}