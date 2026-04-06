// Controllers/AgentsController.cs
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Services;
using Microsoft.AspNetCore.Mvc;
// Controllers/BookmarksController.cs
[ApiController]
[Route("api/[controller]")]
public class BookmarksController : ControllerBase
{
    private readonly ChatService _chatService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public BookmarksController(ChatService chatService, IHttpContextAccessor httpContextAccessor)
    {
        _chatService = chatService;
        _httpContextAccessor = httpContextAccessor;
    }

    private string GetCurrentUserId()
    {
        return _httpContextAccessor.HttpContext?.User?.Identity?.Name ?? "demo_user";
    }
    /*
    [HttpGet("agent/{agentId}")]
    public async Task<ActionResult<List<Bookmark>>> GetBookmarksByAgent(int agentId)
    {
        var userId = GetCurrentUserId();
        var bookmarks = await _chatService.GetUserBookmarksByAgentAsync(userId, agentId);
        return Ok(bookmarks);
    }

    [HttpPost]
    public async Task<ActionResult<Bookmark>> CreateBookmark([FromBody] CreateBookmarkRequest request)
    {
        var userId = GetCurrentUserId();
        var bookmark = await _chatService.CreateBookmarkAsync(userId, request.AgentId, request.SessionId, request.Title, request.Description);
        return Ok(bookmark);
    }
    */
    [HttpDelete("{id}")]
    public async Task<ActionResult> DeleteBookmark(int id)
    {
        var userId = GetCurrentUserId();
        var success = await _chatService.DeleteBookmarkAsync(id, userId);
        if (!success)
            return NotFound();
        return Ok();
    }
}