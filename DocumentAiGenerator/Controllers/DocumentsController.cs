using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using DocumentAiGenerator.Services;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using System.Security.Claims;
using System.Text;

namespace DocumentAiGenerator.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class DocumentsController : ControllerBase
    {
        private readonly ChatService _chatService;
        private readonly GeneratedDocumentRepository _documentRepository;
        private readonly GeneratedDocumentService _generatedDocumentService;
        private readonly ILogger<DocumentsController> _logger;

        public DocumentsController(
            ChatService chatService,
            GeneratedDocumentRepository documentRepository,
            GeneratedDocumentService generatedDocumentService,
            ILogger<DocumentsController> logger)
        {
            _chatService = chatService;
            _documentRepository = documentRepository;
            _generatedDocumentService = generatedDocumentService;
            _logger = logger;
        }

        private string GetCurrentUserId()
        {
            return User.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
                   HttpContext.User?.Identity?.Name ?? "demo_user";
        }

        
        
        [HttpGet("test-generator")]
        public async Task<ActionResult> test()
        {
            try
            {
                string sessionId = "21b7e543-66e9-4361-afe6-77f0c3a3d15f";
                    var genratedAiEnhancedContent = await _generatedDocumentService.ProcessAndEnhanceDocumentFieldsAsync(sessionId);
                
                return Ok();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting document types for user {UserId}", GetCurrentUserId());
                return StatusCode(500, new { error = "��� ��� �� ��� ����� �������" });
            }
        }
        [HttpGet("test-document")]
        public async Task<ActionResult> TestDocument()
        {
                Guid documentId = Guid.Parse("A2D61CCF-84C7-4AF0-BFC5-0EE93BD153B4");
            try
            {
                var document = await _documentRepository.GetDocumentAsync(documentId);

                if (document == null)
                    return NotFound(new { error = "������� ��� ������" });

                return Ok(document.Content);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error previewing document {DocumentId} for user {UserId}",
                    documentId, GetCurrentUserId());
                return StatusCode(500, new { error = "��� ��� �� ������ �������" });
            }
        }
        [HttpGet("test-download")]
        public async Task<ActionResult> DownloadDocument()
        {
            Guid documentId = Guid.Parse("A2D61CCF-84C7-4AF0-BFC5-0EE93BD153B4");
            try
            {
                var document = await _documentRepository.GetDocumentAsync(documentId);
                if (document == null)
                    return NotFound(new { error = "������� ��� ������" });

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
                return StatusCode(500, new { error = "��� �� ����� �������" });
            }
        }
        /// <summary>
        /// ������ ����� �����
        /// </summary>
        [HttpGet("preview/{documentId}")]
        public async Task<ActionResult> PreviewDocument(string documentId)
        {
            try
            {
                var document = await _documentRepository.GetDocumentAsync(Guid.Parse(documentId));

                if (document == null)
                {
                    return NotFound(new { error = "������� ��� ������" });
                }

                return Ok(new { document.Content, document.Format });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error previewing document {DocumentId} for user {UserId}",
                    documentId, GetCurrentUserId());
                return StatusCode(500, new { error = "��� ��� �� ������ �������" });
            }
        }

        /// <summary>
        /// ������ ��� ����� ������� �������
        /// </summary>
        [HttpGet("types")]
        public async Task<ActionResult<List<TemplateDto>>> GetTemplates()
        {
            try
            {
                var templates = await _chatService.GetActiveTemplatesAsync();
                return Ok(templates);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting document types for user {UserId}", GetCurrentUserId());
                return StatusCode(500, new { error = "��� ��� �� ��� ����� �������" });
            }
        }
        


        /// <summary>
        /// ������ ��� ����� ��� ����� ����
        /// </summary>
        [HttpGet("types/{templateId}/sections")]
        public async Task<ActionResult<List<SectionDto>>> GetSections(int templateId)
        {
            try
            {
                var sections = await _chatService.GetSectionsAsync(templateId);
                return Ok(sections);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting sections for document type {TemplateId} and user {UserId}",
                    templateId, GetCurrentUserId());
                return StatusCode(500, new { error = "��� ��� �� ��� ����� �������" });
            }
        }

        /// <summary>
        /// ��� ���� ����� ����� �����
        /// </summary>
        [HttpPost("sessions")]
        public async Task<ActionResult<Session>> StartSession(
            [FromBody] StartSessionRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                var sessionId = Guid.NewGuid().ToString();

                var session = await _chatService.StartDynamicSessionAsync(sessionId, userId, request);
                return Ok(session);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error starting document session for user {UserId}", GetCurrentUserId());
                return StatusCode(500, new { error = "��� ��� �� ��� ���� ����� �������" });
            }
        }

        /// <summary>
        /// ������ ��� �� ������
        /// </summary>
        [HttpPost("sessions/process-field")]
        public async Task<ActionResult<SessionProgressDto>> ProcessField(
            [FromBody] ProcessFieldRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                var progress = await _chatService.ProcessDynamicFieldAsync(userId, request);
                return Ok(progress);
            }
            catch (ValidationException vex)
            {
                return BadRequest(new { error = vex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing field for user {UserId}", GetCurrentUserId());
                return StatusCode(500, new { error = "��� ��� �� ������ ��������" });
            }
        }

        /// <summary>
        /// ������ ��� ���� ������
        /// </summary>
        [HttpGet("sessions/{sessionId}/progress")]
        public async Task<ActionResult<SessionProgressDto>> GetSessionProgress(string sessionId)
        {
            try
            {
                var userId = GetCurrentUserId();
                var progress = await _chatService.GetSessionProgressAsync(sessionId, userId);

                if (progress == null)
                {
                    return NotFound(new { error = "������ ��� ������" });
                }

                return Ok(progress);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting session progress for session {SessionId} and user {UserId}",
                    sessionId, GetCurrentUserId());
                return StatusCode(500, new { error = "��� ��� �� ��� ���� ������" });
            }
        }

        /// <summary>
        /// ����� ������� ��������
        /// </summary>
        [HttpPost("sessions/{sessionId}/generate")]
        public async Task<ActionResult<DocumentGenerationResult>> GenerateDocument(
            string sessionId, [FromBody] GenerateDocumentRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                request.SessionId = sessionId;

                GeneratedDocument document = await _chatService.GenerateDynamicDocumentAsync(sessionId, userId, request);

                var result = new DocumentGenerationResult
                {
                    DocumentId = document.Id,
                    Content = document.Content,
                    Format = request.Format,
                    GeneratedAt = DateTime.UtcNow,
                    DownloadUrl = Url.Action("DownloadDocument", new { document.Id })
                };

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating document for session {SessionId} and user {UserId}",
                    sessionId, GetCurrentUserId());
                return StatusCode(500, new { error = "��� ��� �� ����� �������" });
            }
        }

        /// <summary>
        /// ����� ����� �����
        /// </summary>
        [HttpGet("{documentId}/download")]
        public async Task<ActionResult> DownloadDocument(Guid documentId, [FromQuery] string format = "docx", [FromQuery] int? version = null)
        {
            try
            {
                // T035: Return actual binary file bytes when available (US2)
                var binaryData = await _documentRepository.GetDocumentBytesAsync(documentId);
                if (binaryData.HasValue && binaryData.Value.Bytes != null && binaryData.Value.Bytes.Length > 0)
                {
                    var fmt = binaryData.Value.Format ?? format;
                    var contentType = GetContentType(fmt);
                    var fileName = GetFileName(documentId, fmt);
                    return File(binaryData.Value.Bytes, contentType, fileName);
                }

                // Fallback: return text content as before
                var document = await _documentRepository.GetDocumentAsync(documentId);
                if (document == null)
                    return NotFound(new { error = "Document not found" });

                var fallbackContentType = GetContentType(document.Format ?? "markdown");
                var fallbackFileName = GetFileName(documentId, document.Format ?? "markdown");
                var fileBytes = Encoding.UTF8.GetBytes(document.Content ?? string.Empty);
                return File(fileBytes, fallbackContentType, fallbackFileName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error downloading document {DocumentId}", documentId);
                return StatusCode(500, new { error = "Error downloading document" });
            }
        }

        /// <summary>
        /// ������ ����� �����
        /// </summary>
        [HttpGet("{documentId}/preview")]
        public async Task<ActionResult> PreviewDocument(Guid documentId)
        {
            try
            {
                var document     = await _documentRepository.GetDocumentAsync(documentId);

                if (document == null)
                {
                    return NotFound(new { error = "������� ��� ������" });
                }

                return Ok(new { document.Content, document.Format });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error previewing document {DocumentId} for user {UserId}",
                    documentId, GetCurrentUserId());
                return StatusCode(500, new { error = "��� ��� �� ������ �������" });
            }
        }

        /// <summary>
        /// ������ ��� ����� �������� �������
        /// </summary>
        [HttpGet("sessions")]
        public async Task<ActionResult<List<Session>>> GetUserSessions(int limit = 20)
        {
            try
            {
                var userId = GetCurrentUserId();
                // ��� ������� ����� ����� �� SessionRepository
                // var sessions = await _sessionRepository.GetUserSessionsAsync(userId, limit);
                return Ok(new List<Session>()); // ������
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting user sessions for user {UserId}", GetCurrentUserId());
                return StatusCode(500, new { error = "��� ��� �� ��� �������" });
            }
        }

        // Helper methods
        private string GetContentType(string format)
        {
            return format.ToLower() switch
            {
                "markdown" => "text/markdown",
                "html" => "text/html",
                "docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                "pdf" => "application/pdf",
                _ => "text/plain"
            };
        }

        private string GetFileName(Guid documentId, string format)
        {
            var extension = format.ToLower() switch
            {
                "markdown" => "md",
                "html" => "html",
                "docx" => "docx",
                "pdf" => "pdf",
                _ => "txt"
            };

            return $"document_{documentId:N}.{extension}";
        }
    }
}