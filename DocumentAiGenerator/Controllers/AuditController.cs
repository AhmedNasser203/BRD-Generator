using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using DocumentAiGenerator.Services;
using System.Security.Claims;

namespace DocumentAiGenerator.Controllers;

/// <summary>
/// Controller for document quality audit operations (US6)
/// </summary>
[Authorize]
[ApiController]
[Route("api/audit")]
public class AuditController : ControllerBase
{
    private readonly BrsQualityAuditService _auditService;
    private readonly ILogger<AuditController> _logger;

    public AuditController(
        BrsQualityAuditService auditService,
        ILogger<AuditController> logger)
    {
        _auditService = auditService;
        _logger = logger;
    }

    /// <summary>
    /// Run quality audit for a session and return results synchronously (T079)
    /// </summary>
    [HttpPost("{sessionId}")]
    public async Task<ActionResult<object>> RunAudit(
        string sessionId,
        [FromForm] string? projectName,
        [FromForm] string? documentType)
    {
        try
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId))
                return Unauthorized(new { success = false, error = "Unauthorized" });

            var result = await _auditService.AuditAsync(
                sessionId,
                projectName ?? "مشروع",
                documentType ?? "BRS");

            if (result.Success)
            {
                return Ok(new
                {
                    success = true,
                    sessionId,
                    overallScore = result.OverallScore,
                    summary = result.Summary,
                    message = result.Message,
                    issuesCount = result.AllIssues.Count,
                    issues = result.AllIssues
                });
            }

            return BadRequest(new
            {
                success = false,
                sessionId,
                error = result.Error,
                message = result.Message
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error running audit for session {SessionId}", sessionId);
            return StatusCode(500, new { success = false, error = ex.Message });
        }
    }

    /// <summary>
    /// Get audit results for a session (T080)
    /// Runs a fresh audit and returns results inline
    /// </summary>
    [HttpGet("{sessionId}/report")]
    public async Task<ActionResult<object>> GetAuditReport(
        string sessionId,
        [FromQuery] string? projectName,
        [FromQuery] string? documentType)
    {
        try
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId))
                return Unauthorized();

            var result = await _auditService.AuditAsync(
                sessionId,
                projectName ?? "مشروع",
                documentType ?? "BRS");

            return Ok(new
            {
                sessionId,
                overallScore = result.OverallScore,
                summary = result.Summary,
                issues = result.AllIssues,
                localIssues = result.LocalIssues,
                aiIssues = result.AiIssues
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving audit report for session {SessionId}", sessionId);
            return StatusCode(500, new { error = ex.Message });
        }
    }

    private string GetCurrentUserId()
    {
        return User.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
               User.Identity?.Name ?? "unknown";
    }
}
