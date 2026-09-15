using DocumentAiGenerator.Repositories;
using DocumentAiGenerator.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace DocumentAiGenerator.Controllers;

/// <summary>
/// Admin controller for prompt management (US4 - T030)
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Roles = "Admin")]
public class AdminController : ControllerBase
{
    private readonly PromptRepository _promptRepository;
    private readonly ILogger<AdminController> _logger;

    public AdminController(
        PromptRepository promptRepository,
        ILogger<AdminController> logger)
    {
        _promptRepository = promptRepository;
        _logger = logger;
    }

    /// <summary>
    /// Get all field prompts grouped by template and section (T030)
    /// GET /api/admin/templates/prompts
    /// </summary>
    [HttpGet("templates/prompts")]
    public async Task<ActionResult<object>> GetAllTemplatePrompts()
    {
        try
        {
            var prompts = await _promptRepository.GetAllFieldPromptsAsync();

            // Group by section (would need template info - for now return flat list)
            return Ok(new
            {
                success = true,
                data = prompts.Select(p => new
                {
                    p.Id,
                    p.FieldCode,
                    p.DisplayName,
                    p.EnhancedPrompt,
                    p.ModelHint,
                    p.ExampleOutput,
                    p.OutputFormat,
                    p.OriginalPrompt
                })
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving template prompts");
            return BadRequest(new { success = false, error = ex.Message });
        }
    }

    /// <summary>
    /// Get prompt for a specific field (T030)
    /// GET /api/admin/fields/{fieldCode}/prompt
    /// </summary>
    [HttpGet("fields/{fieldCode}/prompt")]
    public async Task<ActionResult<object>> GetFieldPrompt(string fieldCode)
    {
        try
        {
            var prompt = await _promptRepository.GetFieldPromptAsync(fieldCode);

            if (prompt == null)
            {
                return NotFound(new { success = false, error = $"Field {fieldCode} not found" });
            }

            return Ok(new
            {
                success = true,
                data = new
                {
                    prompt.Id,
                    prompt.FieldCode,
                    prompt.DisplayName,
                    prompt.EnhancedPrompt,
                    prompt.ModelHint,
                    prompt.ExampleOutput,
                    prompt.OutputFormat,
                    prompt.OriginalPrompt
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving field prompt for {FieldCode}", fieldCode);
            return BadRequest(new { success = false, error = ex.Message });
        }
    }

    /// <summary>
    /// Update prompt for a field (T030)
    /// PUT /api/admin/fields/{fieldCode}/prompt
    /// </summary>
    [HttpPut("fields/{fieldCode}/prompt")]
    public async Task<ActionResult<object>> UpdateFieldPrompt(string fieldCode, [FromBody] FieldPromptUpdateRequest request)
    {
        try
        {
            var success = await _promptRepository.UpdateFieldPromptAsync(fieldCode, request);

            if (!success)
            {
                return NotFound(new { success = false, error = $"Field {fieldCode} not found" });
            }

            return Ok(new
            {
                success = true,
                message = "Prompt updated successfully"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating field prompt for {FieldCode}", fieldCode);
            return BadRequest(new { success = false, error = ex.Message });
        }
    }

    /// <summary>
    /// Get prompts grouped by section (T031)
    /// GET /api/admin/sections/{sectionId}/prompts
    /// </summary>
    [HttpGet("sections/{sectionId}/prompts")]
    public async Task<ActionResult<object>> GetSectionPrompts(int sectionId)
    {
        try
        {
            var prompts = await _promptRepository.GetSectionPromptsAsync(sectionId);

            return Ok(new
            {
                success = true,
                data = prompts.Select(p => new
                {
                    p.Id,
                    p.FieldCode,
                    p.DisplayName,
                    p.EnhancedPrompt,
                    p.ModelHint,
                    p.ExampleOutput,
                    p.OutputFormat
                })
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving section prompts for section {SectionId}", sectionId);
            return BadRequest(new { success = false, error = ex.Message });
        }
    }
}
