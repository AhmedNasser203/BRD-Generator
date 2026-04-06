// Controllers/QualityController.cs — US5: BRD Quality Dashboard endpoints (T058)
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using DocumentAiGenerator.Services;
using System.Security.Claims;

namespace DocumentAiGenerator.Controllers
{
    [Authorize]
    public class QualityController : Controller
    {
        private readonly IQualityAnalysisService _qualityAnalysisService;
        private readonly ChatService _chatService;
        private readonly ILogger<QualityController> _logger;

        public QualityController(
            IQualityAnalysisService qualityAnalysisService,
            ChatService chatService,
            ILogger<QualityController> logger)
        {
            _qualityAnalysisService = qualityAnalysisService;
            _chatService = chatService;
            _logger = logger;
        }

        private string GetCurrentUserId() =>
            User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty;

        /// <summary>
        /// Trigger a full AI quality review for the given session (T058).
        /// POST /api/chat/document-sessions/{sessionId}/review
        /// </summary>
        [HttpPost("api/chat/document-sessions/{sessionId}/review")]
        public async Task<ActionResult> TriggerReview(string sessionId)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sessionId))
                    return BadRequest(new { error = "معرف الجلسة مطلوب" });

                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();

                var session = await _chatService.GetSessionAsync(sessionId, userId);
                if (session == null) return Forbid();

                var score = await _qualityAnalysisService.RunReviewAsync(sessionId);
                if (score == null)
                    return NotFound(new { error = "لم يتم العثور على بيانات الجلسة أو حدث خطأ أثناء المراجعة" });

                return Ok(new { success = true, score });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error triggering quality review for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "حدث خطأ أثناء تشغيل مراجعة الجودة" });
            }
        }

        /// <summary>
        /// Return the latest quality report for the given session (T058).
        /// GET /api/chat/document-sessions/{sessionId}/quality
        /// </summary>
        [HttpGet("api/chat/document-sessions/{sessionId}/quality")]
        public async Task<ActionResult> GetQualityReport(string sessionId)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sessionId))
                    return BadRequest(new { error = "معرف الجلسة مطلوب" });

                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId)) return Unauthorized();

                var session = await _chatService.GetSessionAsync(sessionId, userId);
                if (session == null) return Forbid();

                var report = await _qualityAnalysisService.GetQualityReportAsync(sessionId);
                if (report == null)
                    return NotFound(new { error = "لا يوجد تقرير جودة لهذه الجلسة" });

                return Ok(new { success = true, report });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting quality report for session {SessionId}", sessionId);
                return StatusCode(500, new { error = "حدث خطأ أثناء جلب تقرير الجودة" });
            }
        }
    }
}
