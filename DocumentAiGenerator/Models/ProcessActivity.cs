using System.Text.Json.Serialization;

namespace DocumentAiGenerator.Models;

/// <summary>
/// Represents a single activity/step within a business process
/// </summary>
public class ProcessActivity
{
    public int Id { get; set; }
    public int ProcessId { get; set; }
    public string? ActivityCode { get; set; }
    public string? Title { get; set; }
    public string? Role { get; set; }
    public string? Inputs { get; set; }
    public string? Outputs { get; set; }
    public string? Description { get; set; }
    public string? IntegrationPoints { get; set; }
    public string? ReportingRequirements { get; set; }
    public string? Notes { get; set; }
    public int SortOrder { get; set; } = 0;
    public string? AiEnhancedData { get; set; }
    public string Status { get; set; } = "Draft";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    [JsonIgnore]
    public virtual ICollection<ActivityBusinessRule> BusinessRules { get; set; } = new List<ActivityBusinessRule>();
    [JsonIgnore]
    public virtual ICollection<ActivityScreenField> ScreenFields { get; set; } = new List<ActivityScreenField>();
    [JsonIgnore]
    public virtual ICollection<ActivitySystemMessage> SystemMessages { get; set; } = new List<ActivitySystemMessage>();

    // DTO helpers
    [JsonIgnore]
    public int BusinessRulesCount => BusinessRules.Count;
    [JsonIgnore]
    public int ScreenFieldsCount => ScreenFields.Count;
    [JsonIgnore]
    public int SystemMessagesCount => SystemMessages.Count;
}

/// <summary>
/// DTO for API responses - activity with full details
/// </summary>
public class ActivityDetailDto
{
    public int Id { get; set; }
    public int ProcessId { get; set; }
    public string? ActivityCode { get; set; }
    public string? Title { get; set; }
    public string? Role { get; set; }
    public string? Inputs { get; set; }
    public string? Outputs { get; set; }
    public string? Description { get; set; }
    public string? IntegrationPoints { get; set; }
    public string? ReportingRequirements { get; set; }
    public string? Notes { get; set; }
    public int SortOrder { get; set; }
    public string Status { get; set; } = "Draft";
    public List<BusinessRuleDto> BusinessRules { get; set; } = new();
    public List<ScreenFieldDto> ScreenFields { get; set; } = new();
    public List<SystemMessageDto> SystemMessages { get; set; } = new();
}

/// <summary>
/// DTO for activity list item (without child entities)
/// </summary>
public class ActivityDto
{
    public int Id { get; set; }
    public int ProcessId { get; set; }
    public string? ActivityCode { get; set; }
    public string? Title { get; set; }
    public string? Role { get; set; }
    public string? Inputs { get; set; }
    public string? Outputs { get; set; }
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public string Status { get; set; } = "Draft";
    public int BusinessRulesCount { get; set; }
    public int ScreenFieldsCount { get; set; }
    public int SystemMessagesCount { get; set; }
}

/// <summary>
/// Request model for creating an activity
/// </summary>
public class CreateActivityRequest
{
    public string? Title { get; set; }
    public string? Role { get; set; }
}

/// <summary>
/// Request model for updating an activity
/// </summary>
public class UpdateActivityRequest
{
    public string? Title { get; set; }
    public string? Role { get; set; }
    public string? Inputs { get; set; }
    public string? Outputs { get; set; }
    public string? Description { get; set; }
    public string? IntegrationPoints { get; set; }
    public string? ReportingRequirements { get; set; }
    public string? Notes { get; set; }
    public string? Status { get; set; }
}

/// <summary>
/// Request model for reordering activities
/// </summary>
public class ReorderActivitiesRequest
{
    public List<int> ActivityIds { get; set; } = new();
}
