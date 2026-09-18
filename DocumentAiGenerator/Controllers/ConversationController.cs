using System.Security.Claims;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DocumentAiGenerator.Controllers;

/// <summary>The BA's side of the conversational BRS builder (006): gathering chat, section chat and section builds.</summary>
[Authorize]
[ApiController]
[Route("api/conversation/{sessionId}")]
public class ConversationController : ControllerBase
{
    private const string SessionNotFound = "الجلسة غير موجودة.";
    private const string UnexpectedError = "حدث خطأ غير متوقع، حاول مرة أخرى.";

    private readonly ConversationService _conversation;
    private readonly ILogger<ConversationController> _logger;

    public ConversationController(ConversationService conversation, ILogger<ConversationController> logger)
    {
        _conversation = conversation;
        _logger = logger;
    }

    [HttpGet]
    public Task<IActionResult> GetState(string sessionId, [FromQuery] string? scope, [FromQuery] string? sectionCode) =>
        WithSessionAsync(sessionId, session => _conversation.GetStateAsync(session, scope, sectionCode), StatusCodes.Status200OK);

    [HttpPost("start")]
    public Task<IActionResult> Start(string sessionId) =>
        WithSessionAsync(sessionId, session => _conversation.StartAsync(session, BaName(), HttpContext.RequestAborted), StatusCodes.Status200OK);

    [HttpPost("turn")]
    public Task<IActionResult> Turn(string sessionId, [FromBody] ConversationTurnRequest? request) =>
        WithSessionAsync(sessionId,
            session => _conversation.TurnAsync(session, BaName(), request ?? new ConversationTurnRequest(), HttpContext.RequestAborted),
            StatusCodes.Status200OK);

    [HttpPost("sections/{sectionCode}/build")]
    public Task<IActionResult> Build(string sessionId, string sectionCode) =>
        WithSessionAsync(sessionId,
            session => _conversation.RequestBuildAsync(session, CurrentUserId(), sectionCode),
            StatusCodes.Status202Accepted);

    private async Task<IActionResult> WithSessionAsync<T>(
        string sessionId, Func<ConversationSessionRow, Task<ConversationResult<T>>> action, int successStatus)
    {
        try
        {
            var session = await _conversation.GetOwnedSessionAsync(sessionId, CurrentUserId());
            if (session is null) return NotFound(new { error = SessionNotFound });

            var result = await action(session);
            return result.Error is null
                ? StatusCode(successStatus, result.Value)
                : StatusCode(result.StatusCode, new { error = result.Error });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Conversation request failed for session {SessionId}", sessionId);
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = UnexpectedError });
        }
    }

    // Same identity resolution as ChatController so session ownership matches.
    private string CurrentUserId() =>
        User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.Identity?.Name ?? "demo_user";

    private string BaName() =>
        User.FindFirst("ArabicName")?.Value ?? User.FindFirst(ClaimTypes.Name)?.Value ?? "المحلل";
}
