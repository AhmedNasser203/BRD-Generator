// Controllers/ChatController.cs - Updated for Documents Only
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using DocumentAiGenerator.Services;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using System.Security.Claims;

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
        private readonly IConfiguration _configuration;
        private readonly ILogger<ChatController> _logger;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public ChatController(
            ChatService chatService,
            IDocxGeneratorService docxGeneratorService,
            GeneratedDocumentRepository generatedDocumentRepository,
            IVersioningService versioningService,
            IQualityAnalysisService qualityAnalysisService,
            WizardStateService wizardStateService,
            IConfiguration configuration,
            ILogger<ChatController> logger,
            IHttpContextAccessor httpContextAccessor)
        {
            _chatService = chatService;
            _docxGeneratorService = docxGeneratorService;
            _generatedDocumentRepository = generatedDocumentRepository;
            _versioningService = versioningService;
            _qualityAnalysisService = qualityAnalysisService;
            _wizardStateService = wizardStateService;
            _configuration = configuration;
            _logger = logger;
            _httpContextAccessor = httpContextAccessor;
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
        #endregion

        #region MVC Views
        /// <summary>
        /// الصفحة الرئيسية لمولد الوثائق
        /// </summary>
        public async Task<IActionResult> Index()
        {
            try
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                {
                    _logger.LogWarning("User ID is null or empty, redirecting to login");
                    return RedirectToAction("Login", "Auth");
                }

                // تمرير بيانات المستخدم إلى الـ View
                ViewBag.UserId = userId;
                ViewBag.UserName = User.FindFirst(ClaimTypes.Name)?.Value ?? "المستخدم";
                ViewBag.UserEmail = User.FindFirst(ClaimTypes.Email)?.Value;
                ViewBag.ArabicName = User.FindFirst("ArabicName")?.Value;
                ViewBag.EnglishName = User.FindFirst("EnglishName")?.Value;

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
}