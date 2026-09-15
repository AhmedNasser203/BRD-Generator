using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using DocumentAiGenerator.Services;

namespace DocumentAiGenerator.Controllers;

/// <summary>
/// Provides the Server-Sent Events (SSE) endpoint that replaces SignalR.
/// The client opens a persistent GET connection here and receives real-time
/// push notifications for background AI operations.
/// </summary>
[Authorize]
public class SseController : ControllerBase
{
    private readonly SseConnectionManager _sseMgr;
    private readonly ILogger<SseController> _logger;

    public SseController(SseConnectionManager sseMgr, ILogger<SseController> logger)
    {
        _sseMgr = sseMgr;
        _logger = logger;
    }

    /// <summary>
    /// SSE stream. Client subscribes once on page load and listens for events.
    /// Events pushed: SectionAiComplete, FieldProcessingComplete, FieldProcessingFailed,
    /// ReviewStarted, ReviewCompleted, ping (keepalive every 25 s).
    /// </summary>
    [HttpGet("api/sse/connect")]
    public async Task Connect(CancellationToken ct)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                  ?? User.Identity?.Name
                  ?? "unknown";

        Response.ContentType = "text/event-stream";
        Response.Headers["Cache-Control"] = "no-cache, no-store";
        Response.Headers["X-Accel-Buffering"] = "no"; // disable nginx buffering

        var (connId, reader) = _sseMgr.Subscribe(userId);
        _logger.LogInformation("SSE connected: user={UserId} conn={ConnId}", userId, connId);

        try
        {
            // Announce the connection so the client knows the stream is live
            await Response.WriteAsync($"event: connected\ndata: {{\"connId\":\"{connId}\"}}\n\n", ct);
            await Response.Body.FlushAsync(ct);

            // Keepalive ping every 25 seconds to prevent proxy/firewall timeouts
            _ = Task.Run(async () =>
            {
                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        await Task.Delay(25_000, ct);
                        _sseMgr.Push(userId, "ping",
                            new { ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), connId });
                    }
                }
                catch (OperationCanceledException) { }
            }, ct);

            await foreach (var msg in reader.ReadAllAsync(ct))
            {
                await Response.WriteAsync(msg, ct);
                await Response.Body.FlushAsync(ct);
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("SSE disconnected: user={UserId} conn={ConnId}", userId, connId);
        }
        finally
        {
            _sseMgr.Unsubscribe(userId, connId);
        }
    }
}
