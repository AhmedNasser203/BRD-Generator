using System.Text.Json.Serialization;

namespace DocumentAiGenerator.Models;

/// <summary>
/// Business rule governing an activity's behavior
/// </summary>
public class ActivityBusinessRule
{
    public int Id { get; set; }
    public int ActivityId { get; set; }
    public string? RuleCode { get; set; }
    public string? RuleText { get; set; }
    public int SortOrder { get; set; } = 0;
}

/// <summary>
/// DTO for business rule API responses
/// </summary>
public class BusinessRuleDto
{
    public int Id { get; set; }
    public int ActivityId { get; set; }
    public string? RuleCode { get; set; }
    public string? RuleText { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>
/// Request model for batch updating business rules
/// </summary>
public class UpdateBusinessRulesRequest
{
    public List<BusinessRuleInputDto> Rules { get; set; } = new();
}

/// <summary>
/// Input model for creating/updating a business rule
/// </summary>
public class BusinessRuleInputDto
{
    public int? Id { get; set; } // null for new, existing ID for update
    public string? RuleCode { get; set; }
    public string? RuleText { get; set; }
}
