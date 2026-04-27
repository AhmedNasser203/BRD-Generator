// Controllers/ChatController.cs - Updated for Documents Only
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using DocumentAiGenerator.Services;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using System.Security.Claims;
using System.Text.Json;

namespace DocumentAiGenerator.Controllers
{
    [Authorize]
    public class ChatController : Controller
    {
        private readonly ChatService _chatService;
        private readonly IDocxGeneratorService _docxGeneratorService;
        private readonly GeneratedDocumentRepository _generatedDocumentRepository;
        private readonly IVersioningService _versioningService;
        private readonly IQualityAnalysisService _qualityAnalysisService;
        private readonly WizardStateService _wizardStateService;
        private readonly IContextBuilderService _contextBuilderService;
        private readonly AiOrchestrationService _aiOrchestrationService;
        private readonly BrsExportService _brsExportService;
        private readonly IConfiguration _configuration;
        private readonly ILogger<ChatController> _logger;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly UseCaseRepository _ucRepo;
        private readonly N8nService _n8nService;
        private readonly SseConnectionManager _sse;
        private readonly BackgroundAiProcessor _bgAi;

        public ChatController(
            ChatService chatService,
            IDocxGeneratorService docxGeneratorService,
            GeneratedDocumentRepository generatedDocumentRepository,
            IVersioningService versioningService,
            IQualityAnalysisService qualityAnalysisService,
            WizardStateService wizardStateService,
            IContextBuilderService contextBuilderService,
            AiOrchestrationService aiOrchestrationService,
            BrsExportService brsExportService,
            IConfiguration configuration,
            ILogger<ChatController> logger,
            IHttpContextAccessor httpContextAccessor,
            UseCaseRepository ucRepo,
            N8nService n8nService,
            SseConnectionManager sse,
            BackgroundAiProcessor bgAi)
        {
            _chatService = chatService;
            _docxGeneratorService = docxGeneratorService;
            _generatedDocumentRepository = generatedDocumentRepository;
            _versioningService = versioningService;
            _qualityAnalysisService = qualityAnalysisService;
            _wizardStateService = wizardStateService;
            _contextBuilderService = contextBuilderService;
            _aiOrchestrationService = aiOrchestrationService;
            _brsExportService = brsExportService;
            _configuration = configuration;
            _logger = logger;
            _httpContextAccessor = httpContextAccessor;
            _ucRepo = ucRepo;
            _n8nService = n8nService;
            _sse = sse;
            _bgAi = bgAi;
        }

        #region Helper Methods
        private string GetCurrentUserId()
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                userId = _httpContextAccessor.HttpContext?.User?.Identity?.Name ?? "demo_user";
            }
            return userId;
        }

        private async Task<bool> ValidateUserAccess(string sessionId, string userId)
        {
            var session = await _chatService.GetSessionAsync(sessionId, userId);
            return session != null;
        }

        private static readonly JsonSerializerOptions _jsonCI = new() { PropertyNameCaseInsensitive = true };

        private static T? TryParseAs<T>(object? data) where T : class
        {
            if (data == null) return null;
            try { return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(data), _jsonCI); }
            catch { return null; }
        }

        private static List<T>? TryParseList<T>(object? data, string? wrapperKey = null)
        {
            if (data == null) return null;
            try
            {
                var json = JsonSerializer.Serialize(data);
                if (json.TrimStart().StartsWith('['))
                    return JsonSerializer.Deserialize<List<T>>(json, _jsonCI);
                if (wrapperKey != null)
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty(wrapperKey, out var arr))
                        return JsonSerializer.Deserialize<List<T>>(arr.GetRawText(), _jsonCI);
                }
            }
            catch { }
            return null;
        }
        #endregion

        #region MVC Views
        /// <summary>
        /// الصفحة الرئيسية لمولد الوثائق
        /// </summary>
        public async Task<IActionResult> Index(string? sessionId = null)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                {
                    _logger.LogWarning("User ID is null or empty, redirecting to login");
                    return RedirectToAction("Login", "Auth");
                }

                ViewBag.UserId = userId;
                ViewBag.UserName = User.FindFirst(ClaimTypes.Name)?.Value ?? "المستخدم";
                ViewBag.UserEmail = User.FindFirst(ClaimTypes.Email)?.Value;
                ViewBag.ArabicName = User.FindFirst("ArabicName")?.Value;
                ViewBag.EnglishName = User.FindFirst("EnglishName")?.Value;
                // Pass sessionId from route or query string to JS
                ViewBag.InitialSessionId = sessionId
                    ?? HttpContext.Request.Query["sessionId"].FirstOrDefault()
                    ?? string.Empty;

                return View();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading document generator page for user {UserId}", GetCurrentUserId());
                TempData["ErrorMessage"] = "حدث خطأ أثناء تحميل الصفحة";
                return RedirectToAction("Login", "Auth");
            }
        }

        /// <summary>
        /// الحصول على معلومات المستخدم الحالي
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetUserInfo()
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized();
                }

                return Json(new
                {
                    id = userId,
                    name = User.FindFirst(ClaimTypes.Name)?.Value,
                    email = User.FindFirst(ClaimTypes.Email)?.Value,
                    arabicName = User.FindFirst("ArabicName")?.Value,
                    englishName = User.FindFirst("EnglishName")?.Value
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting user info for user {UserId}", GetCurrentUserId());
                return StatusCode(500, new { error = "حدث خطأ أثناء جلب معلومات المستخدم" });
            }
        }
        #endregion

        #region Document Sessions API

        /// <summary>
        /// الحصول على جلسات الوثائق للمستخدم
        /// </summary>
        [HttpGet("api/chat/document-sessions")]
        public async Task<ActionResult<object>> GetSessions()
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized();
                }

                var sessions = await _chatService.GetUserSessionsAsync(userId);

                var today = DateTime.UtcNow.Date;
                var sevenDaysAgo = today.AddDays(-7);
                var oneYearAgo = today.AddYears(-1);

                var groupedSessions = new
                {
                    Today = sessions.Where(s => s.CreatedAt.Date == today).ToList(),
                    Previous7Days = sessions.Where(s => s.CreatedAt.Date < today && s.CreatedAt.Date >= sevenDaysAgo).ToList(),
                    WithinAYear = sessions.Where(s => s.CreatedAt.Date < sevenDaysAgo && s.CreatedAt.Date >= oneYearAgo).ToList()
                };

                return Ok(groupedSessions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting document sessions for user {UserId}", GetCurrentUserId());
                return StatusCode(500, new { error = "حدث خطأ أثناء جلب الجلسات" });
            }
        }

        /// <summary>
        /// إنشاء جلسة وثيقة جديدة
        /// </summary>
        [HttpPost("api/chat/document-sessions")]
        public async Task<ActionResult<Session>> CreateSession([FromBody] StartSessionRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized();
                }

                if (request == null || request.TemplateId <= 0 || string.IsNullOrWhiteSpace(request.ProjectName))
                {
                    return BadRequest(new { error = "بيانات غير صحيحة" });
                }

                var sessionId = Guid.NewGuid().ToString();
                var session = await _chatService.StartDynamicSessionAsync(sessionId, userId, request);
                return Ok(session);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating document session for user {UserId}", GetCurrentUserId());
                return StatusCode(500, new { error = "حدث خطأ أثناء إنشاء جلسة الوثيقة" });
            }
        }

        /// <summary>
        /// تحديث عنوان الجلسة
        /// </summary>
        [HttpPut("api/chat/document-sessions/{sessionId}")]
        public async Task<ActionResult> UpdateSession(string sessionId, [FromBody] UpdateSessionRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized();
                }

                if (string.IsNullOrWhiteSpace(sessionId) || request == null || string.IsNullOrWhiteSpace(request.Title))
                {
                    return BadRequest(new { error = "بيانات غير صحيحة" });
                }

                if (!await ValidateUserAccess(sessionId, userId))
                {
                    return Forbid();
                }

                var success = await _chatService.UpdateSessionTitleAsync(sessionId, userId, request.Title);
                if (!success)
                {
                    return NotFound(new { error = "الجلسة غير موجودة" });
                }

                return Ok(new { message = "تم تحديث عنوان الجلسة بنجاح" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating document session {SessionId} for user {UserId}", sessionId, GetCurrentUserId());
                return StatusCode(500, new { error = "حدث خطأ أثناء تحديث الجلسة" });
            }
        }

        /// <summary>
        /// حذف جلسة وثيقة
        /// </summary>
        [HttpDelete("api/chat/document-sessions/{sessionId}")]
        public async Task<ActionResult> DeleteSession(string sessionId)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized();
                }

                if (string.IsNullOrWhiteSpace(sessionId))
                {
                    return BadRequest(new { error = "معرف الجلسة مطلوب" });
                }

                if (!await ValidateUserAccess(sessionId, userId))
                {
                    return Forbid();
                }

                var success = await _chatService.DeleteSessionAsync(sessionId, userId);
                if (!success)
                {
                    return NotFound(new { error = "الجلسة غير موجودة" });
                }

                return Ok(new { message = "تم حذف الجلسة بنجاح" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting document session {SessionId} for user {UserId}", sessionId, GetCurrentUserId());
                return StatusCode(500, new { error = "حدث خطأ أثناء حذف الجلسة" });
            }
        }

        /// <summary>
        /// معالجة حقل في جلسة الوثيقة
        /// </summary>
        [HttpPost("api/chat/document-sessions/{sessionId}/process-field")]
        public async Task<ActionResult<SessionProgressDto>> ProcessDocumentField(string sessionId, [FromBody] ProcessFieldRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized();
                }

                if (request == null || string.IsNullOrWhiteSpace(request.SessionId))
                {
                    return BadRequest(new { error = "بيانات غير صحيحة" });
                }

                request.SessionId = sessionId;

                if (!await ValidateUserAccess(sessionId, userId))
                {
                    return Forbid();
                }

                var progress = await _chatService.ProcessDynamicFieldAsync(userId, request);
                return Ok(progress);
            }
            catch (ValidationException vex)
            {
                return BadRequest(new { error = vex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing field for session {SessionId} and user {UserId}", sessionId, GetCurrentUserId());
                return StatusCode(500, new { error = "حدث خطأ أثناء معالجة الحقل" });
            }
        }

        /// <summary>
        /// توليد الوثيقة النهائية
        /// </summary>
        [HttpPost("api/chat/document-sessions/{sessionId}/generate")]
        public async Task<ActionResult<DocumentGenerationResult>> GenerateDocument(string sessionId, [FromBody] GenerateDocumentRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();

                if (request == null)
                    request = new GenerateDocumentRequest { SessionId = sessionId, Format = "markdown" };
                else
                    request.SessionId = sessionId;

                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();

                var format = (request.Format ?? "markdown").ToLowerInvariant();

                // T061: Auto-review before generation when configured (US5)
                var autoReview = _configuration.GetValue<bool>("QualitySettings:AutoReviewOnGenerate");
                var skipReview = request.SkipReview;
                if (autoReview && !skipReview)
                {
                    try { await _qualityAnalysisService.RunReviewAsync(sessionId); }
                    catch (Exception reviewEx)
                    {
                        _logger.LogWarning(reviewEx, "Auto quality review failed for session {SessionId}, continuing with generation", sessionId);
                    }
                }

                // T034: DOCX / PDF generation path (US2)
                if (format is "docx" or "pdf")
                {
                    var options = new DocxGenerationOptions { Format = format };
                    byte[] fileBytes;
                    string contentType;
                    string ext;

                    if (format == "pdf")
                    {
                        fileBytes = await _docxGeneratorService.GeneratePdfAsync(sessionId, options);
                        contentType = "application/pdf";
                        ext = "pdf";
                    }
                    else
                    {
                        fileBytes = await _docxGeneratorService.GenerateDocxAsync(sessionId, options);
                        contentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
                        ext = "docx";
                    }

                    // Persist generated bytes to DB
                    var document = await _chatService.GenerateDynamicDocumentAsync(sessionId, userId, request);
                    await _generatedDocumentRepository.SaveDocumentBytesAsync(
                        document.Id, fileBytes, format, fileBytes.Length);

                    return File(fileBytes, contentType,
                        $"BRD_{sessionId}_v1.{ext}");
                }

                // Markdown path (existing behaviour)
                var mdDocument = await _chatService.GenerateDynamicDocumentAsync(sessionId, userId, request);
                var result = new DocumentGenerationResult
                {
                    DocumentId = mdDocument.Id,
                    Content = mdDocument.Content,
                    Format = request.Format,
                    GeneratedAt = DateTime.UtcNow,
                    DownloadUrl = Url.Action("DownloadDocument", "Documents", new { mdDocument.Id })
                };
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating document for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "حدث خطأ أثناء توليد الوثيقة" });
            }
        }

        /// <summary>
        /// الحصول على تقدم الجلسة
        /// </summary>
        [HttpGet("api/chat/document-sessions/{sessionId}/progress")]
        public async Task<ActionResult<SessionProgressDto>> GetSessionProgress(string sessionId)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized();
                }

                if (string.IsNullOrWhiteSpace(sessionId))
                {
                    return BadRequest(new { error = "معرف الجلسة مطلوب" });
                }

                var progress = await _chatService.GetSessionProgressAsync(sessionId, userId);
                if (progress == null)
                {
                    return NotFound(new { error = "الجلسة غير موجودة أو لا يمكن الوصول إليها" });
                }

                return Ok(progress);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting session progress for session {SessionId} and user {UserId}", sessionId, GetCurrentUserId());
                return StatusCode(500, new { error = "حدث خطأ أثناء جلب حالة الجلسة" });
            }
        }

        /// <summary>
        /// الحصول على جميع أنواع الوثائق المتاحة
        /// </summary>
        [HttpGet("api/chat/document-types")]
        public async Task<ActionResult<object>> GetTemplates()
        {
            try
            {
                var templates = await _chatService.GetActiveTemplatesAsync();
                return Ok(templates);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting document types");
                return StatusCode(500, new { error = "حدث خطأ أثناء جلب أنواع الوثائق" });
            }
        }

        /// <summary>
        /// الحصول على قوالب نوع وثيقة معين
        /// </summary>
        [HttpGet("api/chat/document-types/{templateId}/sections")]
        public async Task<ActionResult<object>> GetSections(int templateId)
        {
            try
            {
                var sections = await _chatService.GetSectionsAsync(templateId);
                return Ok(sections);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting sections for document type {TemplateId}", templateId);
                return StatusCode(500, new { error = "حدث خطأ أثناء جلب قوالب الوثائق" });
            }
        }

        [AllowAnonymous][HttpGet("api/dev/docx/{sessionId}")]
        public async Task<IActionResult> DevDocx(string sessionId)
        {
            var b = await _docxGeneratorService.GenerateDocxAsync(sessionId, new DocxGenerationOptions { Format = "docx" });
            return File(b, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", $"BRD_{sessionId}.docx");
        }

        /// <summary>
        /// Download a generated DOCX document directly.
        /// </summary>
        [HttpGet("api/chat/document-sessions/{sessionId}/download-docx")]
        public async Task<IActionResult> DownloadDocx(string sessionId)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();

                var fileBytes = await _docxGeneratorService.GenerateDocxAsync(sessionId, new DocxGenerationOptions { Format = "docx" });
                return File(fileBytes,
                    "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                    $"BRD_{sessionId}.docx");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error downloading DOCX for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "حدث خطأ أثناء إنشاء الملف" });
            }
        }
        #endregion

        #region Bookmarks API

        /// <summary>
        /// الحصول على العلامات المرجعية للمستخدم
        /// </summary>
        [HttpGet("api/chat/bookmarks")]
        public async Task<ActionResult<List<Bookmark>>> GetUserBookmarks()
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized();
                }

                var bookmarks = await _chatService.GetUserBookmarksAsync(userId);
                return Ok(bookmarks);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting bookmarks for user {UserId}", GetCurrentUserId());
                return StatusCode(500, new { error = "حدث خطأ أثناء جلب العلامات المرجعية" });
            }
        }

        /// <summary>
        /// إنشاء علامة مرجعية جديدة
        /// </summary>
        [HttpPost("api/chat/bookmarks")]
        public async Task<ActionResult<Bookmark>> CreateBookmark([FromBody] CreateBookmarkRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized();
                }

                if (request == null || string.IsNullOrWhiteSpace(request.SessionId) || string.IsNullOrWhiteSpace(request.Title))
                {
                    return BadRequest(new { error = "بيانات غير صحيحة" });
                }

                if (!await ValidateUserAccess(request.SessionId, userId))
                {
                    return Forbid();
                }

                var bookmark = await _chatService.CreateBookmarkAsync(userId, request.SessionId, request.Title, request.Description ?? "");
                return Ok(bookmark);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating bookmark for user {UserId}", GetCurrentUserId());
                return StatusCode(500, new { error = "حدث خطأ أثناء إنشاء العلامة المرجعية" });
            }
        }

        /// <summary>
        /// حذف علامة مرجعية
        /// </summary>
        [HttpDelete("api/chat/bookmarks/{bookmarkId}")]
        public async Task<ActionResult> DeleteBookmark(int bookmarkId)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized();
                }

                var success = await _chatService.DeleteBookmarkAsync(bookmarkId, userId);
                if (!success)
                {
                    return NotFound(new { error = "العلامة المرجعية غير موجودة" });
                }

                return Ok(new { message = "تم حذف العلامة المرجعية بنجاح" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting bookmark {BookmarkId} for user {UserId}", bookmarkId, GetCurrentUserId());
                return StatusCode(500, new { error = "حدث خطأ أثناء حذف العلامة المرجعية" });
            }
        }
        // ── US4: Version History Endpoints (T048, T049) ───────────────────────

        [HttpGet("api/chat/document-sessions/{sessionId}/versions")]
        public async Task<ActionResult> GetVersionHistory(string sessionId)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();

                var versions = await _versioningService.GetVersionHistoryAsync(sessionId);
                return Ok(new { success = true, versions });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting version history for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "Error retrieving version history" });
            }
        }

        [HttpGet("api/chat/document-sessions/{sessionId}/versions/{v1}/diff/{v2}")]
        public async Task<ActionResult> GetVersionDiff(string sessionId, int v1, int v2)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();

                var diff = await _versioningService.CompareVersionsAsync(sessionId, v1, v2);
                return Ok(new { success = true, diff });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error comparing versions for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "Error comparing versions" });
            }
        }

        // ── Wizard Document Builder Endpoints (002) ───────────────────────────

        [HttpPost("api/chat/document-sessions/{sessionId}/sections/{sectionId}/submit")]
        public async Task<ActionResult<WizardStateDto>> SubmitSection(
            string sessionId,
            int sectionId,
            [FromBody] Dictionary<int, string> fieldValues)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();

                var state = await _chatService.SubmitSectionAsync(sessionId, userId, sectionId, fieldValues);
                return Ok(state);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error submitting section {SectionId} for session {SessionId}", sectionId, sessionId);
                return StatusCode(500, new { error = "Error saving section" });
            }
        }

        [HttpGet("api/chat/document-sessions/{sessionId}/sections/{sectionId}/fields")]
        public async Task<ActionResult<SectionFieldsDto>> GetSectionFields(string sessionId, int sectionId)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();

                var fields = await _chatService.GetSectionFieldsAsync(sessionId, sectionId);
                return Ok(fields);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting section fields for section {SectionId}, session {SessionId}", sectionId, sessionId);
                return StatusCode(500, new { error = "Error loading section fields" });
            }
        }

        [HttpGet("api/chat/document-sessions/{sessionId}/wizard-state")]
        public async Task<ActionResult<WizardStateDto>> GetWizardState(string sessionId)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();

                var state = await _wizardStateService.GetWizardStateAsync(sessionId);
                return Ok(state);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting wizard state for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "Error loading wizard state" });
            }
        }

        [HttpGet("api/chat/document-sessions/{sessionId}/review-summary")]
        public async Task<ActionResult<ReviewSummaryDto>> GetReviewSummary(string sessionId)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                var session = await _chatService.GetSessionAsync(sessionId, userId);
                if (session == null) return Forbid();

                var summary = await _wizardStateService.GetReviewSummaryAsync(sessionId, session.ProjectName);
                return Ok(summary);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting review summary for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "Error getting review summary" });
            }
        }

        [HttpGet("api/chat/document-sessions/{sessionId}/preview")]
        public async Task<ActionResult<PreviewDocumentDto>> GetPreviewDocument(string sessionId)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();

                var preview = await _chatService.GetPreviewDocumentAsync(sessionId);
                return Ok(preview);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting preview for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "Error assembling preview" });
            }
        }

        [HttpPut("api/chat/document-sessions/{sessionId}/fields/{generatedFieldId}")]
        public async Task<ActionResult> UpdateField(string sessionId, int generatedFieldId, [FromBody] UpdateFieldValueRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();

                var success = await _chatService.UpdateFieldAsync(sessionId, userId, generatedFieldId, request.Value);
                if (!success) return NotFound(new { error = "Field not found" });
                return Ok(new { success = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating field {GeneratedFieldId} for session {SessionId}", generatedFieldId, sessionId);
                return StatusCode(500, new { error = "Error updating field" });
            }
        }

        #endregion

        // ── Field AI Instructions (read-only, any authenticated user) ────────

        [HttpGet("api/chat/fields/{fieldCode}/ai-instructions")]
        public async Task<IActionResult> GetFieldAiInstructions(string fieldCode,
            [FromServices] PromptRepository promptRepository)
        {
            try
            {
                var prompt = await promptRepository.GetFieldPromptAsync(fieldCode);
                if (prompt == null)
                    return Ok(new { success = true, data = (object?)null });

                return Ok(new
                {
                    success = true,
                    data = new
                    {
                        prompt.FieldCode,
                        prompt.DisplayName,
                        enhancedPrompt = prompt.EnhancedPrompt,
                        modelHint = prompt.ModelHint,
                        outputFormat = prompt.OutputFormat,
                        exampleOutput = prompt.ExampleOutput
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading AI instructions for {FieldCode}", fieldCode);
                return BadRequest(new { success = false, error = ex.Message });
            }
        }

        // ── Upload & Parse: Extract text from uploaded DOCX ──────────────────

        [HttpPost]
        [Route("api/documents/upload-and-extract")]
        public async Task<IActionResult> UploadAndExtract(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest(new { error = "No file uploaded" });

            if (!file.FileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { error = "Only .docx files are supported" });

            try
            {
                using var stream = file.OpenReadStream();
                var document = new Syncfusion.DocIO.DLS.WordDocument(stream, Syncfusion.DocIO.FormatType.Docx);
                var text = new System.Text.StringBuilder();

                foreach (Syncfusion.DocIO.DLS.WSection section in document.Sections)
                {
                    foreach (Syncfusion.DocIO.DLS.WParagraph para in section.Body.ChildEntities
                        .OfType<Syncfusion.DocIO.DLS.WParagraph>())
                    {
                        var paraText = para.Text?.Trim();
                        if (!string.IsNullOrWhiteSpace(paraText))
                            text.AppendLine(paraText);
                    }

                    foreach (Syncfusion.DocIO.DLS.WTable table in section.Body.ChildEntities
                        .OfType<Syncfusion.DocIO.DLS.WTable>())
                    {
                        foreach (Syncfusion.DocIO.DLS.WTableRow row in table.Rows)
                        {
                            var cells = new List<string>();
                            foreach (Syncfusion.DocIO.DLS.WTableCell cell in row.Cells)
                            {
                                var cellText = string.Join(" ", cell.Paragraphs
                                    .OfType<Syncfusion.DocIO.DLS.WParagraph>()
                                    .Select(p => p.Text?.Trim())
                                    .Where(t => !string.IsNullOrWhiteSpace(t)));
                                cells.Add(cellText);
                            }
                            text.AppendLine(string.Join(" | ", cells));
                        }
                    }
                }

                document.Close();
                return Ok(new { extractedText = text.ToString(), fileName = file.FileName });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = $"Error extracting text: {ex.Message}" });
            }
        }

        /// <summary>
        /// Enhance a field value using AI with context from completed fields (US4)
        /// </summary>
        [HttpPost("api/ai/enhance-field")]
        public async Task<ActionResult<object>> EnhanceField([FromBody] EnhanceFieldRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized();

                if (request == null || string.IsNullOrEmpty(request.SessionId))
                    return BadRequest(new { error = "بيانات الطلب غير صحيحة" });

                if (!await ValidateUserAccess(request.SessionId, userId))
                    return Forbid();

                // Build context from completed fields using ContextBuilderService
                var contextFields = await _contextBuilderService.BuildContextAsync(
                    request.SessionId,
                    request.DisplayName,
                    request.SectionName);

                // Create a field DTO for the orchestration service
                var fieldDto = new GeneratedDocumentFieldDto
                {
                    FieldId = request.FieldId,
                    FieldCode = request.FieldCode,
                    DisplayName = request.DisplayName,
                    FieldValue = request.FieldValue ?? "",
                    Prompt = "" // Will be loaded from DB by prompt repository
                };

                // Call AI orchestration service
                var result = await _aiOrchestrationService.EnhanceFieldAsync(
                    fieldDto,
                    contextFields,
                    request.ProjectName,
                    request.DocumentType);

                if (!result.Success)
                {
                    return BadRequest(new { success = false, error = result.ErrorMessage });
                }

                return Ok(new
                {
                    success = true,
                    data = new
                    {
                        enhancedValue = result.EnhancedValue,
                        originalValue = result.OriginalValue,
                        contradictions = result.Contradictions ?? new List<ContradictionDto>(),
                        suggestions = result.Suggestions ?? new List<string>()
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error enhancing field {FieldCode} for session {SessionId}", request.FieldCode, request.SessionId);
                return StatusCode(500, new { success = false, error = "حدث خطأ أثناء التحسين" });
            }
        }

        /// <summary>
        /// Export BRS document to DOCX (US7 - T089)
        /// </summary>
        [HttpPost("api/documents/{sessionId}/export")]
        public async Task<IActionResult> ExportDocument(string sessionId, [FromForm] string? projectName)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized();

                var session = await _chatService.GetSessionAsync(sessionId, userId);
                if (session == null)
                    return NotFound(new { error = "Session not found" });

                // Generate DOCX
                var docxBytes = await _brsExportService.ExportAsync(
                    sessionId,
                    projectName ?? session.ProjectName ?? "وثيقة متطلبات الأعمال",
                    "BRS");

                // Return file download
                var fileName = $"{session.ProjectName?.Replace(" ", "_") ?? "BRS_Document"}_{DateTime.UtcNow:yyyyMMddHHmmss}.docx";
                return File(docxBytes, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", fileName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting document for session {SessionId}", sessionId);
                return StatusCode(500, new { error = $"Export failed: {ex.Message}" });
            }
        }

         #region Use Cases API

        // ── List / CRUD ───────────────────────────────────────────────────────

        [HttpGet("api/uc/{sessionId}")]
        public async Task<ActionResult<List<UseCaseSummaryDto>>> GetUseCases(string sessionId)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();

                return Ok(await _ucRepo.GetUseCasesBySessionIdAsync(sessionId));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting use cases for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "حدث خطأ أثناء جلب حالات الاستخدام" });
            }
        }

        [HttpPost("api/uc/{sessionId}")]
        public async Task<ActionResult<UseCaseDetailDto>> CreateUseCase(string sessionId, [FromBody] CreateUseCaseRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (request == null) return BadRequest(new { error = "بيانات غير صحيحة" });

                var id = await _ucRepo.CreateUseCaseAsync(sessionId, request);
                var created = await _ucRepo.GetUseCaseByIdAsync(id);
                return Ok(created);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating use case for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "حدث خطأ أثناء إنشاء حالة الاستخدام" });
            }
        }

        [HttpGet("api/uc/{sessionId}/{id:int}")]
        public async Task<ActionResult<UseCaseDetailDto>> GetUseCase(string sessionId, int id)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (!await _ucRepo.BelongsToSessionAsync(id, sessionId)) return Forbid();

                var uc = await _ucRepo.GetUseCaseByIdAsync(id);
                if (uc == null) return NotFound(new { error = "حالة الاستخدام غير موجودة" });
                return Ok(uc);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting use case {Id} for session {SessionId}", id, sessionId);
                return StatusCode(500, new { error = "حدث خطأ أثناء جلب حالة الاستخدام" });
            }
        }

        [HttpPut("api/uc/{sessionId}/{id:int}")]
        public async Task<ActionResult> UpdateUseCase(string sessionId, int id, [FromBody] UpdateUseCaseMainDataRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (!await _ucRepo.BelongsToSessionAsync(id, sessionId)) return Forbid();
                if (request == null) return BadRequest(new { error = "بيانات غير صحيحة" });

                var success = await _ucRepo.UpdateUseCaseMainDataAsync(id, request);
                if (!success) return NotFound(new { error = "حالة الاستخدام غير موجودة" });
                return Ok(new { success = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating use case {Id} for session {SessionId}", id, sessionId);
                return StatusCode(500, new { error = "حدث خطأ أثناء تحديث حالة الاستخدام" });
            }
        }

        [HttpDelete("api/uc/{sessionId}/{id:int}")]
        public async Task<ActionResult> DeleteUseCase(string sessionId, int id)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (!await _ucRepo.BelongsToSessionAsync(id, sessionId)) return Forbid();

                var success = await _ucRepo.DeleteUseCaseAsync(id);
                if (!success) return NotFound(new { error = "حالة الاستخدام غير موجودة" });
                return Ok(new { success = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting use case {Id} for session {SessionId}", id, sessionId);
                return StatusCode(500, new { error = "حدث خطأ أثناء حذف حالة الاستخدام" });
            }
        }

        [HttpPut("api/uc/{sessionId}/reorder")]
        public async Task<ActionResult> ReorderUseCases(string sessionId, [FromBody] ReorderUseCasesRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (request?.UseCaseIds == null) return BadRequest(new { error = "بيانات غير صحيحة" });

                var success = await _ucRepo.ReorderUseCasesAsync(sessionId, request.UseCaseIds);
                return Ok(new { success });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reordering use cases for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "حدث خطأ أثناء إعادة ترتيب حالات الاستخدام" });
            }
        }

        // ── Tab CRUD ──────────────────────────────────────────────────────────

        [HttpPut("api/uc/{sessionId}/{id:int}/business-rules")]
        public async Task<ActionResult> SaveBusinessRules(string sessionId, int id, [FromBody] UpdateUcBusinessRulesRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (!await _ucRepo.BelongsToSessionAsync(id, sessionId)) return Forbid();
                if (request == null) return BadRequest(new { error = "بيانات غير صحيحة" });

                var count = await _ucRepo.BatchReplaceBusinessRulesAsync(id, request.Rules);
                return Ok(new { success = true, count });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving business rules for use case {Id}", id);
                return StatusCode(500, new { error = "حدث خطأ أثناء حفظ قواعد الأعمال" });
            }
        }

        [HttpPut("api/uc/{sessionId}/{id:int}/screen-fields")]
        public async Task<ActionResult> SaveScreenFields(string sessionId, int id, [FromBody] UpdateUcScreenFieldsRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (!await _ucRepo.BelongsToSessionAsync(id, sessionId)) return Forbid();
                if (request == null) return BadRequest(new { error = "بيانات غير صحيحة" });

                var count = await _ucRepo.BatchReplaceScreenFieldsAsync(id, request.Fields);
                return Ok(new { success = true, count });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving screen fields for use case {Id}", id);
                return StatusCode(500, new { error = "حدث خطأ أثناء حفظ حقول الشاشة" });
            }
        }

        [HttpPut("api/uc/{sessionId}/{id:int}/system-messages")]
        public async Task<ActionResult> SaveSystemMessages(string sessionId, int id, [FromBody] UpdateUcSystemMessagesRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (!await _ucRepo.BelongsToSessionAsync(id, sessionId)) return Forbid();
                if (request == null) return BadRequest(new { error = "بيانات غير صحيحة" });

                var count = await _ucRepo.BatchReplaceSystemMessagesAsync(id, request.Messages);
                return Ok(new { success = true, count });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving system messages for use case {Id}", id);
                return StatusCode(500, new { error = "حدث خطأ أثناء حفظ رسائل النظام" });
            }
        }

        // ── AI Agents ─────────────────────────────────────────────────────────

        [HttpPost("api/uc/{sessionId}/{id:int}/ai/main-data")]
        public async Task<ActionResult> AiMainData(string sessionId, int id)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (!await _ucRepo.BelongsToSessionAsync(id, sessionId)) return Forbid();

                var uc = await _ucRepo.GetUseCaseByIdAsync(id);
                if (uc == null) return NotFound(new { error = "حالة الاستخدام غير موجودة" });

                var session = await _chatService.GetSessionAsync(sessionId, userId);
                var systemName = session?.ProjectName ?? string.Empty;

                static string? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
                var resp = await _n8nService.CallUcMainDataAgentAsync(new UcMainDataAgentRequest
                {
                    SystemName = systemName,
                    UcTitle = uc.Title,
                    UcDescription = Nz(uc.Description),
                    UcRole = Nz(uc.Role),
                    UcType = Nz(uc.UcType),
                    UcInputs = Nz(uc.Inputs),
                    UcOutputs = Nz(uc.Outputs),
                    UcIntegrationPoints = Nz(uc.IntegrationPoints),
                    UcReporting = Nz(uc.ReportingRequirements),
                    UcNotes = Nz(uc.Notes)
                });

                if (!resp.Success)
                    return BadRequest(new { success = false, error = resp.Error });

                await _ucRepo.SaveAiEnhancedDataAsync(id, JsonSerializer.Serialize(resp.Data));

                var update = TryParseAs<UpdateUseCaseMainDataRequest>(resp.Data);
                if (update != null)
                    await _ucRepo.UpdateUseCaseMainDataAsync(id, update);

                return Ok(new { success = true, data = resp.Data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling UC main data agent for use case {Id}", id);
                return StatusCode(500, new { error = "حدث خطأ أثناء تشغيل وكيل البيانات الرئيسية" });
            }
        }

        [HttpPost("api/uc/{sessionId}/{id:int}/ai/business-rules")]
        public async Task<ActionResult> AiBusinessRules(string sessionId, int id)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (!await _ucRepo.BelongsToSessionAsync(id, sessionId)) return Forbid();

                var uc = await _ucRepo.GetUseCaseByIdAsync(id);
                if (uc == null) return NotFound(new { error = "حالة الاستخدام غير موجودة" });

                var session = await _chatService.GetSessionAsync(sessionId, userId);

                object? mainData = null;
                if (!string.IsNullOrEmpty(uc.AiEnhancedData))
                    mainData = JsonSerializer.Deserialize<object>(uc.AiEnhancedData);

                static string? Nz2(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
                var resp = await _n8nService.CallUcBusinessRulesAgentAsync(new UcBusinessRulesAgentRequest
                {
                    SystemName = session?.ProjectName ?? string.Empty,
                    UcTitle = uc.Title,
                    UcType = Nz2(uc.UcType),
                    UcRole = Nz2(uc.Role),
                    UcDescription = Nz2(uc.Description),
                    MainData = mainData,
                    ScreenFields = uc.ScreenFields.Count > 0 ? uc.ScreenFields.Cast<object>().ToList() : null
                });

                if (!resp.Success)
                    return BadRequest(new { success = false, error = resp.Error });

                var rules = TryParseList<UcBusinessRuleInputDto>(resp.Data, "businessRules");
                if (rules != null && rules.Count > 0)
                    await _ucRepo.BatchReplaceBusinessRulesAsync(id, rules);

                return Ok(new { success = true, data = resp.Data, count = rules?.Count ?? 0 });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling UC business rules agent for use case {Id}", id);
                return StatusCode(500, new { error = "حدث خطأ أثناء تشغيل وكيل قواعد الأعمال" });
            }
        }

        [HttpPost("api/uc/{sessionId}/{id:int}/ai/screen-fields")]
        public async Task<ActionResult> AiScreenFields(string sessionId, int id)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (!await _ucRepo.BelongsToSessionAsync(id, sessionId)) return Forbid();

                var uc = await _ucRepo.GetUseCaseByIdAsync(id);
                if (uc == null) return NotFound(new { error = "حالة الاستخدام غير موجودة" });

                var session = await _chatService.GetSessionAsync(sessionId, userId);

                object? mainData = null;
                if (!string.IsNullOrEmpty(uc.AiEnhancedData))
                    mainData = JsonSerializer.Deserialize<object>(uc.AiEnhancedData);

                static string? Nz3(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
                var resp = await _n8nService.CallUcScreenFieldsAgentAsync(new UcScreenFieldsAgentRequest
                {
                    SystemName = session?.ProjectName ?? string.Empty,
                    UcTitle = uc.Title,
                    UcType = Nz3(uc.UcType),
                    UcRole = Nz3(uc.Role),
                    UcDescription = Nz3(uc.Description),
                    MainData = mainData,
                    BusinessRules = uc.BusinessRules.Count > 0 ? uc.BusinessRules.Cast<object>().ToList() : null
                });

                if (!resp.Success)
                    return BadRequest(new { success = false, error = resp.Error });

                var fields = TryParseList<UcScreenFieldInputDto>(resp.Data, "screenFields");
                if (fields != null && fields.Count > 0)
                    await _ucRepo.BatchReplaceScreenFieldsAsync(id, fields);

                return Ok(new { success = true, data = resp.Data, count = fields?.Count ?? 0 });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling UC screen fields agent for use case {Id}", id);
                return StatusCode(500, new { error = "حدث خطأ أثناء تشغيل وكيل حقول الشاشة" });
            }
        }

        [HttpPost("api/uc/{sessionId}/{id:int}/ai/system-messages")]
        public async Task<ActionResult> AiSystemMessages(string sessionId, int id)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (!await _ucRepo.BelongsToSessionAsync(id, sessionId)) return Forbid();

                var uc = await _ucRepo.GetUseCaseByIdAsync(id);
                if (uc == null) return NotFound(new { error = "حالة الاستخدام غير موجودة" });

                var session = await _chatService.GetSessionAsync(sessionId, userId);

                object? mainData = null;
                if (!string.IsNullOrEmpty(uc.AiEnhancedData))
                    mainData = JsonSerializer.Deserialize<object>(uc.AiEnhancedData);

                static string? Nz4(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
                var resp = await _n8nService.CallUcSystemMessagesAgentAsync(new UcSystemMessagesAgentRequest
                {
                    SystemName = session?.ProjectName ?? string.Empty,
                    UcTitle = uc.Title,
                    UcType = Nz4(uc.UcType),
                    UcRole = Nz4(uc.Role),
                    MainData = mainData,
                    ScreenFields = uc.ScreenFields.Count > 0 ? uc.ScreenFields.Cast<object>().ToList() : null,
                    BusinessRules = uc.BusinessRules.Count > 0 ? uc.BusinessRules.Cast<object>().ToList() : null
                });

                if (!resp.Success)
                    return BadRequest(new { success = false, error = resp.Error });

                var messages = TryParseList<UcSystemMessageInputDto>(resp.Data, "systemMessages");
                if (messages != null && messages.Count > 0)
                    await _ucRepo.BatchReplaceSystemMessagesAsync(id, messages);

                return Ok(new { success = true, data = resp.Data, count = messages?.Count ?? 0 });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling UC system messages agent for use case {Id}", id);
                return StatusCode(500, new { error = "حدث خطأ أثناء تشغيل وكيل رسائل النظام" });
            }
        }

        /// <summary>Run all 4 UC AI agents in sequence: Main Data → BRs → Screen Fields → System Messages</summary>
        [HttpPost("api/uc/{sessionId}/{id:int}/ai/all")]
        public async Task<ActionResult> AiAllAgents(string sessionId, int id)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();
                if (!await _ucRepo.BelongsToSessionAsync(id, sessionId)) return Forbid();

                var uc = await _ucRepo.GetUseCaseByIdAsync(id);
                if (uc == null) return NotFound(new { error = "حالة الاستخدام غير موجودة" });

                var session = await _chatService.GetSessionAsync(sessionId, userId);
                var systemName = session?.ProjectName ?? string.Empty;
                var results = new Dictionary<string, object?>();
                static string? NzA(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

                // ── Agent 1: Main Data ────────────────────────────────────────
                var mainDataResp = await _n8nService.CallUcMainDataAgentAsync(new UcMainDataAgentRequest
                {
                    SystemName = systemName,
                    UcTitle = uc.Title,
                    UcDescription = NzA(uc.Description),
                    UcRole = NzA(uc.Role),
                    UcType = NzA(uc.UcType),
                    UcInputs = NzA(uc.Inputs),
                    UcOutputs = NzA(uc.Outputs),
                    UcIntegrationPoints = NzA(uc.IntegrationPoints),
                    UcReporting = NzA(uc.ReportingRequirements),
                    UcNotes = NzA(uc.Notes)
                });

                if (mainDataResp.Success)
                {
                    await _ucRepo.SaveAiEnhancedDataAsync(id, JsonSerializer.Serialize(mainDataResp.Data));
                    var upd = TryParseAs<UpdateUseCaseMainDataRequest>(mainDataResp.Data);
                    if (upd != null) await _ucRepo.UpdateUseCaseMainDataAsync(id, upd);
                    results["mainData"] = mainDataResp.Data;
                }
                else { results["mainDataError"] = mainDataResp.Error; }

                // Reload so Agent 2 sees fresh data
                uc = await _ucRepo.GetUseCaseByIdAsync(id) ?? uc;

                // ── Agent 2: Business Rules ───────────────────────────────────
                var brResp = await _n8nService.CallUcBusinessRulesAgentAsync(new UcBusinessRulesAgentRequest
                {
                    SystemName = systemName,
                    UcTitle = uc.Title,
                    UcType = NzA(uc.UcType),
                    UcRole = NzA(uc.Role),
                    UcDescription = NzA(uc.Description),
                    MainData = mainDataResp.Success ? mainDataResp.Data : null
                });

                List<UcBusinessRuleInputDto>? parsedRules = null;
                if (brResp.Success)
                {
                    parsedRules = TryParseList<UcBusinessRuleInputDto>(brResp.Data, "businessRules");
                    if (parsedRules != null && parsedRules.Count > 0)
                        await _ucRepo.BatchReplaceBusinessRulesAsync(id, parsedRules);
                    results["businessRules"] = brResp.Data;
                }
                else { results["businessRulesError"] = brResp.Error; }

                // ── Agent 3: Screen Fields (skip for action-only) ─────────────
                List<UcScreenFieldInputDto>? parsedFields = null;
                if (uc.UcType != "action-only")
                {
                    var sfResp = await _n8nService.CallUcScreenFieldsAgentAsync(new UcScreenFieldsAgentRequest
                    {
                        SystemName = systemName,
                        UcTitle = uc.Title,
                        UcType = NzA(uc.UcType),
                        UcRole = NzA(uc.Role),
                        UcDescription = NzA(uc.Description),
                        MainData = mainDataResp.Success ? mainDataResp.Data : null,
                        BusinessRules = parsedRules?.Cast<object>().ToList()
                    });

                    if (sfResp.Success)
                    {
                        parsedFields = TryParseList<UcScreenFieldInputDto>(sfResp.Data, "screenFields");
                        if (parsedFields != null && parsedFields.Count > 0)
                            await _ucRepo.BatchReplaceScreenFieldsAsync(id, parsedFields);
                        results["screenFields"] = sfResp.Data;
                    }
                    else { results["screenFieldsError"] = sfResp.Error; }

                    // Reload so Agent 4 sees linked screen fields from DB
                    uc = await _ucRepo.GetUseCaseByIdAsync(id) ?? uc;
                }

                // ── Agent 4: System Messages ──────────────────────────────────
                var smResp = await _n8nService.CallUcSystemMessagesAgentAsync(new UcSystemMessagesAgentRequest
                {
                    SystemName = systemName,
                    UcTitle = uc.Title,
                    UcType = NzA(uc.UcType),
                    UcRole = NzA(uc.Role),
                    MainData = mainDataResp.Success ? mainDataResp.Data : null,
                    ScreenFields = uc.ScreenFields.Count > 0 ? uc.ScreenFields.Cast<object>().ToList() : parsedFields?.Cast<object>().ToList(),
                    BusinessRules = uc.BusinessRules.Count > 0 ? uc.BusinessRules.Cast<object>().ToList() : parsedRules?.Cast<object>().ToList()
                });

                if (smResp.Success)
                {
                    var msgs = TryParseList<UcSystemMessageInputDto>(smResp.Data, "systemMessages");
                    if (msgs != null && msgs.Count > 0)
                        await _ucRepo.BatchReplaceSystemMessagesAsync(id, msgs);
                    results["systemMessages"] = smResp.Data;
                }
                else { results["systemMessagesError"] = smResp.Error; }

                return Ok(new { success = true, results });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error running all UC agents for use case {Id}", id);
                return StatusCode(500, new { error = "حدث خطأ أثناء تشغيل وكلاء الذكاء الاصطناعي" });
            }
        }

        // ── Final review: orchestrates all UC agents that haven't been enriched yet ──
        // Returns 202 immediately and streams progress over SSE as `reviewProgress`,
        // ending with `reviewDone`. The client opens the review screen when this fires.
        [HttpPost("api/sessions/{sessionId}/finalize-review")]
        public async Task<ActionResult> FinalizeReview(string sessionId)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();
                if (!await ValidateUserAccess(sessionId, userId)) return Forbid();

                var session = await _chatService.GetSessionAsync(sessionId, userId);
                var systemName = session?.ProjectName ?? string.Empty;

                var ucSummaries = await _ucRepo.GetUseCasesBySessionIdAsync(sessionId);
                var ucList = new List<UseCaseDetailDto>();
                foreach (var u in ucSummaries)
                {
                    var d = await _ucRepo.GetUseCaseByIdAsync(u.Id);
                    if (d != null) ucList.Add(d);
                }

                // A UC needs enrichment if any of: no AI main-data, no business rules,
                // no screen fields (when not action-only), or no system messages.
                bool NeedsEnrichment(UseCaseDetailDto uc) =>
                    uc.BusinessRules.Count == 0
                    || (uc.UcType != "action-only" && uc.ScreenFields.Count == 0)
                    || uc.SystemMessages.Count == 0;

                var pending = ucList.Where(NeedsEnrichment).ToList();

                // Find fields that still need AI enrichment (DataProcessingTypeId == 2, status != Complete)
                var allFields = (await _generatedDocumentRepository.GetGeneratedFieldsAsync(sessionId)).ToList();
                var pendingFields = allFields
                    .Where(f => f.DataProcessingTypeId == 2 && f.AiProcessingStatus != 2)
                    .ToList();

                int total = pending.Count + pendingFields.Count;

                if (total == 0)
                {
                    _sse.Push(userId, "reviewDone", new { sessionId, total = 0, processed = 0 });
                    return Accepted(new { success = true, total = 0, ucCount = 0, fieldCount = 0 });
                }

                // Kick off pending-field enrichment per section (fire-and-forget). The
                // BackgroundAiProcessor pushes FieldProcessingComplete/Failed events as each
                // field finishes; the UI uses those alongside our reviewProgress events.
                if (pendingFields.Count > 0)
                {
                    foreach (var grp in pendingFields.GroupBy(f => f.SectionId ?? 0))
                    {
                        _bgAi.ProcessSectionFieldsAsync(
                            sessionId,
                            grp.Key,
                            grp.ToList(),
                            userId,
                            session?.ProjectName);
                    }
                }

                // Fire-and-forget UC orchestration (fields run in parallel via BackgroundAiProcessor)
                int ucTotal = pending.Count;
                _ = Task.Run(async () =>
                {
                    int done = 0;
                    foreach (var uc in pending)
                    {
                        _sse.Push(userId, "reviewProgress", new
                        {
                            sessionId,
                            kind = "uc",
                            current = done,
                            total = ucTotal,
                            currentItem = uc.Title,
                            phase = "starting"
                        });

                        try
                        {
                            await RunAllAgentsForUcAsync(sessionId, uc.Id, systemName);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Finalize review: agent run failed for UC {Id}", uc.Id);
                        }

                        done++;
                        _sse.Push(userId, "reviewProgress", new
                        {
                            sessionId,
                            kind = "uc",
                            current = done,
                            total = ucTotal,
                            currentItem = uc.Title,
                            phase = "done"
                        });
                    }
                    _sse.Push(userId, "reviewDone", new { sessionId, total = ucTotal, processed = done });
                });

                return Accepted(new
                {
                    success = true,
                    total,
                    ucCount = pending.Count,
                    fieldCount = pendingFields.Count
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error starting finalize review for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "تعذر بدء المراجعة الذكية" });
            }
        }

        // Same orchestration as AiAllAgents but reusable inside FinalizeReview.
        // We re-fetch the UC between agents because each agent persists into the same row.
        private async Task RunAllAgentsForUcAsync(string sessionId, int ucId, string systemName)
        {
            static string? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

            var uc = await _ucRepo.GetUseCaseByIdAsync(ucId);
            if (uc == null) return;

            var mainDataResp = await _n8nService.CallUcMainDataAgentAsync(new UcMainDataAgentRequest
            {
                SystemName = systemName,
                UcTitle = uc.Title,
                UcDescription = Nz(uc.Description),
                UcRole = Nz(uc.Role),
                UcType = Nz(uc.UcType),
                UcInputs = Nz(uc.Inputs),
                UcOutputs = Nz(uc.Outputs),
                UcIntegrationPoints = Nz(uc.IntegrationPoints),
                UcReporting = Nz(uc.ReportingRequirements),
                UcNotes = Nz(uc.Notes)
            });
            if (mainDataResp.Success)
            {
                await _ucRepo.SaveAiEnhancedDataAsync(ucId, JsonSerializer.Serialize(mainDataResp.Data));
                var upd = TryParseAs<UpdateUseCaseMainDataRequest>(mainDataResp.Data);
                if (upd != null) await _ucRepo.UpdateUseCaseMainDataAsync(ucId, upd);
            }

            uc = await _ucRepo.GetUseCaseByIdAsync(ucId) ?? uc;

            var brResp = await _n8nService.CallUcBusinessRulesAgentAsync(new UcBusinessRulesAgentRequest
            {
                SystemName = systemName,
                UcTitle = uc.Title,
                UcType = Nz(uc.UcType),
                UcRole = Nz(uc.Role),
                UcDescription = Nz(uc.Description),
                MainData = mainDataResp.Success ? mainDataResp.Data : null
            });
            List<UcBusinessRuleInputDto>? parsedRules = null;
            if (brResp.Success)
            {
                parsedRules = TryParseList<UcBusinessRuleInputDto>(brResp.Data, "businessRules");
                if (parsedRules != null && parsedRules.Count > 0)
                    await _ucRepo.BatchReplaceBusinessRulesAsync(ucId, parsedRules);
            }

            List<UcScreenFieldInputDto>? parsedFields = null;
            if (uc.UcType != "action-only")
            {
                var sfResp = await _n8nService.CallUcScreenFieldsAgentAsync(new UcScreenFieldsAgentRequest
                {
                    SystemName = systemName,
                    UcTitle = uc.Title,
                    UcType = Nz(uc.UcType),
                    UcRole = Nz(uc.Role),
                    UcDescription = Nz(uc.Description),
                    MainData = mainDataResp.Success ? mainDataResp.Data : null,
                    BusinessRules = parsedRules?.Cast<object>().ToList()
                });
                if (sfResp.Success)
                {
                    parsedFields = TryParseList<UcScreenFieldInputDto>(sfResp.Data, "screenFields");
                    if (parsedFields != null && parsedFields.Count > 0)
                        await _ucRepo.BatchReplaceScreenFieldsAsync(ucId, parsedFields);
                }
                uc = await _ucRepo.GetUseCaseByIdAsync(ucId) ?? uc;
            }

            var smResp = await _n8nService.CallUcSystemMessagesAgentAsync(new UcSystemMessagesAgentRequest
            {
                SystemName = systemName,
                UcTitle = uc.Title,
                UcType = Nz(uc.UcType),
                UcRole = Nz(uc.Role),
                MainData = mainDataResp.Success ? mainDataResp.Data : null,
                ScreenFields = uc.ScreenFields.Count > 0 ? uc.ScreenFields.Cast<object>().ToList() : parsedFields?.Cast<object>().ToList(),
                BusinessRules = uc.BusinessRules.Count > 0 ? uc.BusinessRules.Cast<object>().ToList() : parsedRules?.Cast<object>().ToList()
            });
            if (smResp.Success)
            {
                var msgs = TryParseList<UcSystemMessageInputDto>(smResp.Data, "systemMessages");
                if (msgs != null && msgs.Count > 0)
                    await _ucRepo.BatchReplaceSystemMessagesAsync(ucId, msgs);
            }
        }

        #endregion
    }

    // Request models
    public class UpdateSessionRequest
    {
        public string Title { get; set; }
    }

    public class CreateBookmarkRequest
    {
        public string SessionId { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
    }

    public class UpdateFieldValueRequest
    {
        public string Value { get; set; } = string.Empty;
    }

    public class EnhanceFieldRequest
    {
        public string SessionId { get; set; } = string.Empty;
        public int FieldId { get; set; }
        public string FieldCode { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string SectionName { get; set; } = string.Empty;
        public string FieldValue { get; set; } = string.Empty;
        public string ProjectName { get; set; } = string.Empty;
        public string DocumentType { get; set; } = "BRS";
    }
}