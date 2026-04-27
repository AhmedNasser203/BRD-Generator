using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using DocumentAiGenerator.Services;
using System.Security.Claims;

namespace DocumentAiGenerator.Controllers;

/// <summary>
/// Controller for document import operations (US5)
/// </summary>
[Authorize]
[ApiController]
[Route("api/documents")]
public class DocumentImportController : ControllerBase
{
    private readonly IDocumentImportService _importService;
    private readonly ILogger<DocumentImportController> _logger;
    private readonly string _uploadFolder;

    public DocumentImportController(
        IDocumentImportService importService,
        ILogger<DocumentImportController> logger,
        IWebHostEnvironment environment)
    {
        _importService = importService;
        _logger = logger;
        _uploadFolder = Path.Combine(environment.ContentRootPath, "Uploads", "Imports");

        // Ensure upload folder exists
        Directory.CreateDirectory(_uploadFolder);
    }

    /// <summary>
    /// Import a BRS document from uploaded DOCX file
    /// </summary>
    [HttpPost("import")]
    public async Task<ActionResult<object>> ImportDocument(
        IFormFile file,
        [FromForm] string? sessionId,
        [FromForm] bool extractProcesses = true,
        [FromForm] bool extractBusinessRules = true,
        [FromForm] bool extractScreenFields = true,
        [FromForm] bool extractMessages = true)
    {
        try
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId))
                return Unauthorized(new { success = false, error = "Unauthorized" });

            if (file == null || file.Length == 0)
                return BadRequest(new { success = false, error = "No file uploaded" });

            if (file.ContentType != "application/vnd.openxmlformats-officedocument.wordprocessingml.document" &&
                !file.FileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { success = false, error = "Only .docx files are supported" });
            }

            // Create session if not provided
            if (string.IsNullOrEmpty(sessionId))
            {
                sessionId = $"import_{userId}_{DateTime.UtcNow:yyyyMMddHHmmss}";
            }

            // Save uploaded file temporarily
            var filePath = Path.Combine(_uploadFolder, $"{sessionId}_{file.FileName}");
            await using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            try
            {
                _logger.LogInformation("Import started for session {SessionId}, file {FileName}", sessionId, file.FileName);

                // Import the document
                var options = new ImportOptions
                {
                    ExtractProcesses = extractProcesses,
                    ExtractBusinessRules = extractBusinessRules,
                    ExtractScreenFields = extractScreenFields,
                    ExtractMessages = extractMessages,
                    FlagAmbiguous = true
                };

                var result = await _importService.ImportAsync(sessionId, filePath, options);

                if (result.Success)
                {
                    return Ok(new
                    {
                        success = true,
                        sessionId,
                        message = result.Message,
                        sectionsFound = result.SectionsFound,
                        fieldsExtracted = result.FieldsExtracted,
                        processesFound = result.ProcessesFound,
                        activitiesFound = result.ActivitiesFound
                    });
                }
                else
                {
                    return BadRequest(new
                    {
                        success = false,
                        error = result.Error,
                        message = result.Message
                    });
                }
            }
            finally
            {
                // Clean up uploaded file
                if (System.IO.File.Exists(filePath))
                {
                    System.IO.File.Delete(filePath);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error importing document");
            return StatusCode(500, new { success = false, error = ex.Message });
        }
    }

    private string GetCurrentUserId()
    {
        return User.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
               User.Identity?.Name ?? "unknown";
    }
}

/// <summary>
/// Request model for document import
/// </summary>
public class DocumentImportRequest
{
    public string? SessionId { get; set; }
    public bool ExtractProcesses { get; set; } = true;
    public bool ExtractBusinessRules { get; set; } = true;
    public bool ExtractScreenFields { get; set; } = true;
    public bool ExtractMessages { get; set; } = true;
}

/// <summary>
/// Imported field data
/// </summary>
public class ImportedField
{
    public string SectionCode { get; set; } = string.Empty;
    public string FieldCode { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string FieldType { get; set; } = "text";
    public string? Prompt { get; set; }
}

/// <summary>
/// Imported process data
/// </summary>
public class ImportedProcess
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public List<ImportedActivity>? Activities { get; set; }
}

/// <summary>
/// Imported activity data
/// </summary>
public class ImportedActivity
{
    public int ProcessId { get; set; }
    public string ActivityCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Inputs { get; set; } = string.Empty;
    public string Outputs { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public List<ImportedBusinessRule>? BusinessRules { get; set; }
    public List<ImportedScreenField>? ScreenFields { get; set; }
    public List<ImportedSystemMessage>? SystemMessages { get; set; }
}

/// <summary>
/// Imported business rule data
/// </summary>
public class ImportedBusinessRule
{
    public string RuleCode { get; set; } = string.Empty;
    public string RuleText { get; set; } = string.Empty;
}

/// <summary>
/// Imported screen field data
/// </summary>
public class ImportedScreenField
{
    public string FieldCode { get; set; } = string.Empty;
    public string FieldTitle { get; set; } = string.Empty;
    public string FieldType { get; set; } = "Text";
    public bool IsMandatory { get; set; }
    public string? Notes { get; set; }
    public List<string>? LinkedMessageCodes { get; set; }
}

/// <summary>
/// Imported system message data
/// </summary>
public class ImportedSystemMessage
{
    public string MessageCode { get; set; } = string.Empty;
    public string MessageText { get; set; } = string.Empty;
    public string MessageType { get; set; } = "Info";
    public string? Channel { get; set; }
}
