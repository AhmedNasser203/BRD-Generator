using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using System.Text.Json;

namespace DocumentAiGenerator.Services;

/// <summary>
/// Service for quality auditing BRS documents (US6)
/// Combines local validation checks with AI-powered semantic analysis
/// </summary>
public class BrsQualityAuditService
{
    private readonly ILogger<BrsQualityAuditService> _logger;
    private readonly N8nService _n8nService;
    private readonly GeneratedDocumentRepository _generatedDocumentRepository;
    private readonly ProcessRepository _processRepository;

    public BrsQualityAuditService(
        ILogger<BrsQualityAuditService> logger,
        N8nService n8nService,
        GeneratedDocumentRepository generatedDocumentRepository,
        ProcessRepository processRepository)
    {
        _logger = logger;
        _n8nService = n8nService;
        _generatedDocumentRepository = generatedDocumentRepository;
        _processRepository = processRepository;
    }

    /// <summary>
    /// Run complete quality audit for a session
    /// </summary>
    public async Task<AuditResult> AuditAsync(string sessionId, string projectName, string documentType)
    {
        var result = new AuditResult { SessionId = sessionId };

        try
        {
            _logger.LogInformation("Audit {SessionId}: Loading data...", sessionId);

            // Load document data
            var fields = (await _generatedDocumentRepository.GetGeneratedFieldsAsync(sessionId)).ToList();
            var processes = (await _processRepository.GetProcessesBySessionIdAsync(sessionId)).ToList();

            _logger.LogInformation("Audit {SessionId}: Running local checks...", sessionId);

            // Run local validation checks
            var localIssues = RunLocalChecks(fields, processes);
            result.LocalIssues = localIssues;

            _logger.LogInformation("Audit {SessionId}: Running AI semantic analysis...", sessionId);

            // Run AI semantic checks via n8n
            var aiIssues = await RunAiSemanticChecksAsync(sessionId, fields, processes, projectName, documentType);
            result.AiIssues = aiIssues;

            _logger.LogInformation("Audit {SessionId}: Compiling report...", sessionId);

            // Combine and categorize issues
            result.AllIssues = localIssues.Concat(aiIssues).ToList();
            result.OverallScore = CalculateOverallScore(result.AllIssues);
            result.Summary = GenerateSummary(result.AllIssues);

            _logger.LogInformation("Audit {SessionId}: Complete. Score={Score}, Issues={Count}", sessionId, result.OverallScore, result.AllIssues.Count);

            result.Success = true;
            result.Message = $"تم التدقيق: {result.AllIssues.Count}Issues";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error auditing document {SessionId}", sessionId);
            result.Success = false;
            result.Error = ex.Message;
            result.Message = $"فشل التدقيق: {ex.Message}";
        }

        return result;
    }

    /// <summary>
    /// Run local validation checks
    /// </summary>
    private List<AuditIssue> RunLocalChecks(List<GeneratedDocumentFieldDto> fields, List<ProcessDto> processes)
    {
        var issues = new List<AuditIssue>();

        // Check 1: Code uniqueness (BR/MSG/FLD sequential)
        issues.AddRange(CheckCodeUniqueness(fields, processes));

        // Check 2: Mandatory field completeness
        issues.AddRange(CheckMandatoryFields(fields));

        // Check 3: Mermaid syntax validation (if flow diagram exists)
        issues.AddRange(CheckMermaidSyntax(fields));

        // Check 4: Process-activity consistency
        issues.AddRange(CheckProcessActivityConsistency(processes));

        return issues;
    }

    /// <summary>
    /// Check for duplicate codes
    /// </summary>
    private List<AuditIssue> CheckCodeUniqueness(List<GeneratedDocumentFieldDto> fields, List<ProcessDto> processes)
    {
        var issues = new List<AuditIssue>();

        // Check field codes
        var fieldCodes = fields.Where(f => !string.IsNullOrWhiteSpace(f.FieldCode)).ToList();
        var duplicateFieldCodes = fieldCodes
            .GroupBy(f => f.FieldCode)
            .Where(g => g.Count() > 1)
            .ToList();

        foreach (var dup in duplicateFieldCodes)
        {
            issues.Add(new AuditIssue
            {
                Category = "Consistency",
                Severity = "High",
                Code = "DUP_FIELD_CODE",
                Message = $"حقل مكرر الرمز: {dup.Key}",
                Location = string.Join(", ", dup.Select(f => f.DisplayName)),
                Suggestion = "يجب أن تكون رموز الحقول فريدة"
            });
        }

        // Note: Business rule uniqueness would require loading full process details
        // This check is skipped here as ProcessDto only contains summary data

        return issues;
    }

    /// <summary>
    /// Check mandatory fields are complete
    /// </summary>
    private List<AuditIssue> CheckMandatoryFields(List<GeneratedDocumentFieldDto> fields)
    {
        var issues = new List<AuditIssue>();

        // Critical fields that must have values
        var criticalFieldCodes = new[] { "BUSINESS_NEED", "OBJECTIVES" };

        foreach (var criticalCode in criticalFieldCodes)
        {
            var field = fields.FirstOrDefault(f => f.FieldCode == criticalCode);
            if (field != null && string.IsNullOrWhiteSpace(field.FieldValue) &&
                string.IsNullOrWhiteSpace(field.AiEnhancedValue))
            {
                issues.Add(new AuditIssue
                {
                    Category = "Completeness",
                    Severity = "High",
                    Code = "MISSING_CRITICAL",
                    Message = $"حقل أساسي فارغ: {field.DisplayName}",
                    Location = field.SectionName ?? "غير محدد",
                    Suggestion = "يجب تعبئة جميع الحقول الأساسية"
                });
            }
        }

        return issues;
    }

    /// <summary>
    /// Validate Mermaid diagram syntax
    /// </summary>
    private List<AuditIssue> CheckMermaidSyntax(List<GeneratedDocumentFieldDto> fields)
    {
        var issues = new List<AuditIssue>();

        var flowDiagramField = fields.FirstOrDefault(f =>
            f.FieldCode == "FLOW_DIAGRAM" || f.DisplayName.Contains("مخطط"));

        if (flowDiagramField != null)
        {
            var diagramCode = flowDiagramField.AiEnhancedValue ?? flowDiagramField.FieldValue;

            if (!string.IsNullOrWhiteSpace(diagramCode))
            {
                // Basic Mermaid syntax validation
                if (!diagramCode.Contains("flowchart") && !diagramCode.Contains("graph"))
                {
                    issues.Add(new AuditIssue
                    {
                        Category = "Syntax",
                        Severity = "Medium",
                        Code = "INVALID_MERMAID",
                        Message = "كود مخطط Mermaid غير صالح",
                        Location = flowDiagramField.DisplayName,
                        Suggestion = "يجب أن يبدأ مخطط Mermaid بـ flowchart أو graph"
                    });
                }
            }
        }

        return issues;
    }

    /// <summary>
    /// Check process-activity consistency
    /// </summary>
    private List<AuditIssue> CheckProcessActivityConsistency(List<ProcessDto> processes)
    {
        var issues = new List<AuditIssue>();

        foreach (var process in processes)
        {
            if (process.ActivitiesCount == 0)
            {
                issues.Add(new AuditIssue
                {
                    Category = "Completeness",
                    Severity = "Medium",
                    Code = "EMPTY_PROCESS",
                    Message = $"إجراء بدون أنشطة: {process.Title}",
                    Location = process.Title ?? "غير محدد",
                    Suggestion = "يجب إضافة نشاط واحد على الأقل لكل إجراء"
                });
            }
        }

        return issues;
    }

    /// <summary>
    /// Run AI semantic checks via n8n
    /// </summary>
    private async Task<List<AuditIssue>> RunAiSemanticChecksAsync(
        string sessionId,
        List<GeneratedDocumentFieldDto> fields,
        List<ProcessDto> processes,
        string projectName,
        string documentType)
    {
        try
        {
            var aiIssues = new List<AuditIssue>();

            // Call n8n quality audit webhook
            var auditResult = await _n8nService.QualityAuditAsync(sessionId, fields, processes, projectName, documentType);

            if (auditResult != null && auditResult.AiIssues != null)
            {
                aiIssues.AddRange(auditResult.AiIssues);
            }

            return aiIssues;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "AI semantic audit failed, continuing with local checks only");
            return new List<AuditIssue>();
        }
    }

    /// <summary>
    /// Calculate overall quality score
    /// </summary>
    private int CalculateOverallScore(List<AuditIssue> issues)
    {
        if (!issues.Any()) return 100;

        var highSeverity = issues.Count(i => i.Severity == "High");
        var mediumSeverity = issues.Count(i => i.Severity == "Medium");
        var lowSeverity = issues.Count(i => i.Severity == "Low");

        var score = 100 - (highSeverity * 15) - (mediumSeverity * 8) - (lowSeverity * 3);
        return Math.Max(0, Math.Min(100, score));
    }

    /// <summary>
    /// Generate audit summary
    /// </summary>
    private string GenerateSummary(List<AuditIssue> issues)
    {
        var highCount = issues.Count(i => i.Severity == "High");
        var mediumCount = issues.Count(i => i.Severity == "Medium");
        var lowCount = issues.Count(i => i.Severity == "Low");

        return $"تم العثور على {issues.Count} مشاكل: {highCount} عالية، {mediumCount} متوسطة، {lowCount} منخفضة";
    }

}

/// <summary>
/// Result of quality audit operation
/// </summary>
public class AuditResult
{
    public bool Success { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? Error { get; set; }
    public int OverallScore { get; set; }
    public string Summary { get; set; } = string.Empty;
    public List<AuditIssue> LocalIssues { get; set; } = new();
    public List<AuditIssue> AiIssues { get; set; } = new();
    public List<AuditIssue> AllIssues { get; set; } = new();
}

/// <summary>
/// Quality audit issue
/// </summary>
public class AuditIssue
{
    public string Category { get; set; } = string.Empty; // Completeness, Consistency, Syntax
    public string Severity { get; set; } = string.Empty; // High, Medium, Low
    public string Code { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Suggestion { get; set; } = string.Empty;
}
