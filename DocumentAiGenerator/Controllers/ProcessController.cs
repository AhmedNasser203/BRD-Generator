using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using DocumentAiGenerator.Services;
using System.Security.Claims;

namespace DocumentAiGenerator.Controllers;

/// <summary>
/// REST API controller for business process management (US1, US3)
/// </summary>
[Authorize]
[ApiController]
[Route("api/processes")]
public class ProcessController : ControllerBase
{
    private readonly ProcessRepository _processRepository;
    private readonly AiOrchestrationService _aiOrchestrationService;
    private readonly GeneratedDocumentRepository _generatedDocumentRepository;
    private readonly ILogger<ProcessController> _logger;

    public ProcessController(
        ProcessRepository processRepository,
        AiOrchestrationService aiOrchestrationService,
        GeneratedDocumentRepository generatedDocumentRepository,
        ILogger<ProcessController> logger)
    {
        _processRepository = processRepository;
        _aiOrchestrationService = aiOrchestrationService;
        _generatedDocumentRepository = generatedDocumentRepository;
        _logger = logger;
    }

    private string GetCurrentUserId() =>
        User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "unknown";

    #region Process CRUD

    /// <summary>
    /// List all processes for a session
    /// </summary>
    [HttpGet("{sessionId}")]
    public async Task<ActionResult<object>> GetProcesses(string sessionId)
    {
        try
        {
            var processes = await _processRepository.GetProcessesBySessionIdAsync(sessionId);
            return Ok(new { success = true, data = processes });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting processes for session {SessionId}", sessionId);
            return StatusCode(500, new { success = false, error = "Failed to retrieve processes" });
        }
    }

    /// <summary>
    /// Create a new process
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<object>> CreateProcess([FromBody] CreateProcessRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
                return BadRequest(new { success = false, error = "Invalid request" });

            var processId = await _processRepository.CreateProcessAsync(request.SessionId, request.Title);
            var process = await _processRepository.GetProcessByIdAsync(processId);

            return CreatedAtAction(nameof(GetProcesses), new { sessionId = request.SessionId },
                new { success = true, data = process });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating process for session {SessionId}", request.SessionId);
            return StatusCode(500, new { success = false, error = "Failed to create process" });
        }
    }

    /// <summary>
    /// Update an existing process
    /// </summary>
    [HttpPut("{id}")]
    public async Task<ActionResult<object>> UpdateProcess(int id, [FromBody] UpdateProcessRequest request)
    {
        try
        {
            var success = await _processRepository.UpdateProcessAsync(id, request);
            if (!success)
                return NotFound(new { success = false, error = "Process not found" });

            var process = await _processRepository.GetProcessByIdAsync(id);
            return Ok(new { success = true, data = process });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating process {Id}", id);
            return StatusCode(500, new { success = false, error = "Failed to update process" });
        }
    }

    /// <summary>
    /// Delete a process (cascades to activities and child entities)
    /// </summary>
    [HttpDelete("{id}")]
    public async Task<ActionResult<object>> DeleteProcess(int id)
    {
        try
        {
            var success = await _processRepository.DeleteProcessAsync(id);
            if (!success)
                return NotFound(new { success = false, error = "Process not found" });

            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting process {Id}", id);
            return StatusCode(500, new { success = false, error = "Failed to delete process" });
        }
    }

    /// <summary>
    /// Reorder processes within a session
    /// </summary>
    [HttpPut("{sessionId}/reorder")]
    public async Task<ActionResult<object>> ReorderProcesses(string sessionId, [FromBody] ReorderProcessesRequest request)
    {
        try
        {
            var success = await _processRepository.ReorderProcessesAsync(sessionId, request.ProcessIds);
            if (!success)
                return BadRequest(new { success = false, error = "Failed to reorder processes" });

            var processes = await _processRepository.GetProcessesBySessionIdAsync(sessionId);
            return Ok(new { success = true, data = processes });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reordering processes for session {SessionId}", sessionId);
            return StatusCode(500, new { success = false, error = "Failed to reorder processes" });
        }
    }

    #endregion

    #region Activity CRUD

    /// <summary>
    /// List all activities for a process
    /// </summary>
    [HttpGet("{processId}/activities")]
    public async Task<ActionResult<object>> GetActivities(int processId)
    {
        try
        {
            var activities = await _processRepository.GetActivitiesByProcessIdAsync(processId);
            return Ok(new { success = true, data = activities });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting activities for process {ProcessId}", processId);
            return StatusCode(500, new { success = false, error = "Failed to retrieve activities" });
        }
    }

    /// <summary>
    /// Get activity with full details (rules, fields, messages)
    /// </summary>
    [HttpGet("activity/{id}")]
    public async Task<ActionResult<object>> GetActivity(int id)
    {
        try
        {
            var activity = await _processRepository.GetActivityWithDetailsAsync(id);
            if (activity == null)
                return NotFound(new { success = false, error = "Activity not found" });

            return Ok(new { success = true, data = activity });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting activity {Id}", id);
            return StatusCode(500, new { success = false, error = "Failed to retrieve activity" });
        }
    }

    /// <summary>
    /// Create a new activity
    /// </summary>
    [HttpPost("{processId}/activities")]
    public async Task<ActionResult<object>> CreateActivity(int processId, [FromBody] CreateActivityRequest request)
    {
        try
        {
            var activityId = await _processRepository.CreateActivityAsync(processId, request);
            var activity = await _processRepository.GetActivityWithDetailsAsync(activityId);

            return Ok(new { success = true, data = activity });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating activity for process {ProcessId}", processId);
            return StatusCode(500, new { success = false, error = "Failed to create activity" });
        }
    }

    /// <summary>
    /// Update an existing activity
    /// </summary>
    [HttpPut("activity/{id}")]
    public async Task<ActionResult<object>> UpdateActivity(int id, [FromBody] UpdateActivityRequest request)
    {
        try
        {
            var success = await _processRepository.UpdateActivityAsync(id, request);
            if (!success)
                return NotFound(new { success = false, error = "Activity not found" });

            var activity = await _processRepository.GetActivityWithDetailsAsync(id);
            return Ok(new { success = true, data = activity });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating activity {Id}", id);
            return StatusCode(500, new { success = false, error = "Failed to update activity" });
        }
    }

    /// <summary>
    /// Delete an activity (cascades to rules, fields, messages)
    /// </summary>
    [HttpDelete("activity/{id}")]
    public async Task<ActionResult<object>> DeleteActivity(int id)
    {
        try
        {
            var success = await _processRepository.DeleteActivityAsync(id);
            if (!success)
                return NotFound(new { success = false, error = "Activity not found" });

            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting activity {Id}", id);
            return StatusCode(500, new { success = false, error = "Failed to delete activity" });
        }
    }

    /// <summary>
    /// Reorder activities within a process
    /// </summary>
    [HttpPut("{processId}/activities/reorder")]
    public async Task<ActionResult<object>> ReorderActivities(int processId, [FromBody] ReorderActivitiesRequest request)
    {
        try
        {
            var success = await _processRepository.ReorderActivitiesAsync(processId, request.ActivityIds);
            if (!success)
                return BadRequest(new { success = false, error = "Failed to reorder activities" });

            var activities = await _processRepository.GetActivitiesByProcessIdAsync(processId);
            return Ok(new { success = true, data = activities });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reordering activities for process {ProcessId}", processId);
            return StatusCode(500, new { success = false, error = "Failed to reorder activities" });
        }
    }

    #endregion

    #region Batch Child Entity Operations

    /// <summary>
    /// Update all business rules for an activity (full replacement)
    /// </summary>
    [HttpPut("activity/{activityId}/business-rules")]
    public async Task<ActionResult<object>> UpdateBusinessRules(int activityId, [FromBody] UpdateBusinessRulesRequest request)
    {
        try
        {
            var count = await _processRepository.UpdateBusinessRulesBatchAsync(activityId, request.Rules);
            var activity = await _processRepository.GetActivityWithDetailsAsync(activityId);
            return Ok(new { success = true, data = new { rulesCount = count, activity } });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating business rules for activity {ActivityId}", activityId);
            return StatusCode(500, new { success = false, error = "Failed to update business rules" });
        }
    }

    /// <summary>
    /// Update all screen fields for an activity (full replacement)
    /// </summary>
    [HttpPut("activity/{activityId}/screen-fields")]
    public async Task<ActionResult<object>> UpdateScreenFields(int activityId, [FromBody] UpdateScreenFieldsRequest request)
    {
        try
        {
            var count = await _processRepository.UpdateScreenFieldsBatchAsync(activityId, request.Fields);
            var activity = await _processRepository.GetActivityWithDetailsAsync(activityId);
            return Ok(new { success = true, data = new { screenFieldsCount = count, activity } });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating screen fields for activity {ActivityId}", activityId);
            return StatusCode(500, new { success = false, error = "Failed to update screen fields" });
        }
    }

    /// <summary>
    /// Update all system messages for an activity (full replacement)
    /// </summary>
    [HttpPut("activity/{activityId}/system-messages")]
    public async Task<ActionResult<object>> UpdateSystemMessages(int activityId, [FromBody] UpdateSystemMessagesRequest request)
    {
        try
        {
            var count = await _processRepository.UpdateSystemMessagesBatchAsync(activityId, request.Messages);
            var activity = await _processRepository.GetActivityWithDetailsAsync(activityId);
            return Ok(new { success = true, data = new { systemMessagesCount = count, activity } });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating system messages for activity {ActivityId}", activityId);
            return StatusCode(500, new { success = false, error = "Failed to update system messages" });
        }
    }

    #endregion

    #region AI Activity Generation

    /// <summary>
    /// Regenerate activity content using AI (US3)
    /// </summary>
    [HttpPost("activity/{activityId}/regenerate")]
    public async Task<ActionResult<object>> RegenerateActivity(int activityId)
    {
        try
        {
            // Get activity details
            var activity = await _processRepository.GetActivityWithDetailsAsync(activityId);
            if (activity == null)
                return NotFound(new { success = false, error = "Activity not found" });

            // Get process info
            var process = await _processRepository.GetProcessByIdAsync(activity.ProcessId);
            if (process == null)
                return NotFound(new { success = false, error = "Process not found" });

            // Get previous activities for context
            var activities = await _processRepository.GetActivitiesByProcessIdAsync(activity.ProcessId);
            var previousActivities = activities
                .Where(a => a.Id != activityId)
                .Select(a => new ActivityContext
                {
                    Code = a.ActivityCode,
                    Title = a.Title,
                    Role = a.Role
                })
                .Take(5)
                .ToList();

            // Build document context from completed wizard fields
            var documentContext = await BuildDocumentContextAsync(process.SessionId);

            // Call AI orchestration
            var result = await _aiOrchestrationService.GenerateActivityAsync(
                activity.ProcessId,
                activity.Title ?? "Untitled",
                activity.Role ?? "غير محدد",
                process.Title ?? "Untitled Process",
                process.Description ?? "",
                previousActivities,
                documentContext);

            if (!result.Success)
            {
                return BadRequest(new { success = false, error = result.Error });
            }

            // Update activity with AI-generated content
            await _processRepository.UpdateActivityAsync(activityId, new UpdateActivityRequest
            {
                Description = result.Description,
                Inputs = result.Inputs,
                Outputs = result.Outputs,
                IntegrationPoints = result.IntegrationPoints,
                ReportingRequirements = result.ReportingRequirements,
                Notes = result.Notes
            });

            // Update business rules
            if (result.BusinessRules.Any())
            {
                await _processRepository.UpdateBusinessRulesBatchAsync(activityId, result.BusinessRules);
            }

            // Update screen fields
            if (result.ScreenFields.Any())
            {
                await _processRepository.UpdateScreenFieldsBatchAsync(activityId, result.ScreenFields);
            }

            // Update system messages
            if (result.SystemMessages.Any())
            {
                await _processRepository.UpdateSystemMessagesBatchAsync(activityId, result.SystemMessages);
            }

            // Get updated activity
            var updatedActivity = await _processRepository.GetActivityWithDetailsAsync(activityId);

            return Ok(new { success = true, data = updatedActivity });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error regenerating activity {ActivityId}", activityId);
            return StatusCode(500, new { success = false, error = "Failed to regenerate activity" });
        }
    }

    /// <summary>
    /// Generate flow diagram for a process (US3)
    /// </summary>
    [HttpPost("{processId}/flow-diagram")]
    public async Task<ActionResult<object>> GenerateFlowDiagram(int processId)
    {
        try
        {
            var process = await _processRepository.GetProcessByIdAsync(processId);
            if (process == null)
                return NotFound(new { success = false, error = "Process not found" });

            var activities = await _processRepository.GetActivitiesByProcessIdAsync(processId);
            var activitySummaries = activities.Select(a => new ActivitySummary
            {
                Code = a.ActivityCode,
                Title = a.Title,
                Role = a.Role
            }).ToList();

            var result = await _aiOrchestrationService.GenerateFlowDiagramAsync(
                processId,
                process.Title ?? "Untitled",
                process.Description ?? "",
                activitySummaries);

            if (!result.Success)
            {
                return BadRequest(new { success = false, error = result.Error });
            }

            // Update process with flow diagram
            await _processRepository.UpdateProcessAsync(processId, new UpdateProcessRequest
            {
                FlowDiagram = result.MermaidCode
            });

            return Ok(new { success = true, data = new { mermaidCode = result.MermaidCode } });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating flow diagram for process {ProcessId}", processId);
            return StatusCode(500, new { success = false, error = "Failed to generate flow diagram" });
        }
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Build document context from completed wizard fields for AI context injection
    /// </summary>
    private async Task<DocumentContext> BuildDocumentContextAsync(string sessionId)
    {
        var context = new DocumentContext();
        try
        {
            var fields = (await _generatedDocumentRepository.GetGeneratedFieldsAsync(sessionId)).ToList();
            if (!fields.Any()) return context;

            var businessNeed = fields.FirstOrDefault(f => f.FieldCode == "BUSINESS_NEED");
            if (businessNeed != null)
                context.BusinessNeed = businessNeed.AiEnhancedValue ?? businessNeed.FieldValue ?? "";

            var objectives = fields.FirstOrDefault(f => f.FieldCode == "OBJECTIVES");
            if (objectives != null)
            {
                var val = objectives.AiEnhancedValue ?? objectives.FieldValue ?? "";
                if (val.TrimStart().StartsWith('['))
                {
                    try
                    {
                        context.Objectives = System.Text.Json.JsonDocument.Parse(val).RootElement
                            .EnumerateArray()
                            .Select(e => e.GetString() ?? "")
                            .Where(s => !string.IsNullOrEmpty(s))
                            .ToList();
                    }
                    catch { context.Objectives = new List<string> { val }; }
                }
                else
                {
                    context.Objectives = new List<string> { val };
                }
            }

            var roles = fields.FirstOrDefault(f => f.FieldCode == "ROLES");
            if (roles != null)
            {
                var val = roles.AiEnhancedValue ?? roles.FieldValue ?? "";
                if (val.TrimStart().StartsWith('['))
                {
                    try
                    {
                        context.Roles = System.Text.Json.JsonDocument.Parse(val).RootElement
                            .EnumerateArray()
                            .Select(e => e.GetString() ?? "")
                            .Where(s => !string.IsNullOrEmpty(s))
                            .ToList();
                    }
                    catch { context.Roles = new List<string> { val }; }
                }
                else
                {
                    context.Roles = new List<string> { val };
                }
            }

            // Set project name from session context
            var projectField = fields.FirstOrDefault(f => f.FieldCode == "PROJECT_NAME");
            if (projectField != null)
                context.ProjectName = projectField.AiEnhancedValue ?? projectField.FieldValue ?? "";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error building document context for session {SessionId}", sessionId);
        }
        return context;
    }

    #endregion
}
