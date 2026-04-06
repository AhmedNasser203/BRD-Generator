using Microsoft.AspNetCore.Authorization;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using DocumentAiGenerator.Services;
using DocumentAiGenerator.Repositories;
using DocumentAiGenerator.Models;

namespace DocumentAiGenerator.Controllers
{
    [ApiController]
    [Route("api/documents")]
    [Authorize]
    public class DocumentController : ControllerBase
    {
        private readonly DynamicTemplateService _templateService;
        private readonly DynamicSessionManager _sessionManager;
        private readonly GeneratedDocumentRepository _documentRepository;
        private readonly ILogger<DocumentController> _logger;

        public DocumentController(
            DynamicTemplateService templateService,
            DynamicSessionManager sessionManager,
            GeneratedDocumentRepository documentRepository,
            ILogger<DocumentController> logger)
        {
            _templateService = templateService;
            _sessionManager = sessionManager;
            _documentRepository = documentRepository;
            _logger = logger;
        }

        [HttpGet("types")]
        public async Task<ActionResult<List<TemplateDto>>> GetTemplates()
        {
            try
            {
                var templates = await _templateService.GetActiveTemplatesAsync();
                return Ok(templates);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving document types");
                return StatusCode(500, new { error = "خطأ في جلب أنواع الوثائق" });
            }
        }

        [HttpGet("types/{templateId}/sections")]
        public async Task<ActionResult<List<SectionDto>>> GetSections(int templateId)
        {
            try
            {
                var sections = await _templateService.GetSectionsByTemplateAsync(templateId);
                return Ok(sections);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving sections for document type {TemplateId}", templateId);
                return StatusCode(500, new { error = "خطأ في جلب قوالب الوثائق" });
            }
        }

        [HttpGet("sections/{sectionId}/fields")]
        public async Task<ActionResult<List<FieldDto>>> GetFields(int sectionId)
        {
            try
            {
                var fields = await _templateService.GetFieldsAsync(sectionId);
                return Ok(fields);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving fields for section {SectionId}", sectionId);
                return StatusCode(500, new { error = "خطأ في جلب حقول القالب" });
            }
        }

        [HttpPost("sessions")]
        public async Task<ActionResult<Session>> CreateSession([FromBody] StartSessionRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                var sessionId = Guid.NewGuid().ToString();

                var session = await _sessionManager.StartSessionAsync(sessionId, userId, request);
                return Ok(session);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating document session");
                return StatusCode(500, new { error = "خطأ في إنشاء جلسة الوثيقة" });
            }
        }

        [HttpGet("sessions/{sessionId}/progress")]
        public async Task<ActionResult<SessionProgressDto>> GetSessionProgress(string sessionId)
        {
            try
            {
                var userId = GetCurrentUserId();
                var progress = await _sessionManager.GetSessionProgressAsync(sessionId, userId);

                if (progress == null)
                    return NotFound(new { error = "الجلسة غير موجودة" });

                return Ok(progress);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting session progress for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "خطأ في جلب حالة الجلسة" });
            }
        }

        [HttpPost("sessions/{sessionId}/fields")]
        public async Task<ActionResult<SessionProgressDto>> ProcessField(string sessionId, [FromBody] ProcessFieldRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                request.SessionId = sessionId; // Ensure session ID matches

                var progress = await _sessionManager.ProcessFieldAsync(userId, request);
                return Ok(progress);
            }
            catch (Models.ValidationException ex)
            {
                return BadRequest(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing field for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "خطأ في معالجة الحقل" });
            }
        }

        [HttpGet("download/{documentId}")]
        public async Task<ActionResult> DownloadDocument(Guid documentId)
        {
            try
            {
                var document = await _documentRepository.GetDocumentAsync(documentId);
                if (document == null )
                    return NotFound(new { error = "الوثيقة غير موجودة" });

                var contentType = document.Format switch
                {
                    "markdown" => "text/markdown",
                    "docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                    "pdf" => "application/pdf",
                    _ => "text/plain"
                };

                var fileName = $"Document_{documentId:N}.{document.Format}";
                return File(System.Text.Encoding.UTF8.GetBytes(document.Content), contentType, fileName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error downloading document {DocumentId}", documentId);
                return StatusCode(500, new { error = "خطأ في تحميل الوثيقة" });
            }
        }

        private string GetCurrentUserId()
        {
            return User.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
                   throw new UnauthorizedAccessException("User not authenticated");
        }
    }
}
