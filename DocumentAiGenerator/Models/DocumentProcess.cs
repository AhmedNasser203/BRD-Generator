using System.Text.Json.Serialization;

namespace DocumentAiGenerator.Models;

/// <summary>
/// Represents a business process within a BRS document
/// </summary>
public class DocumentProcess
{
    public int Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public int SortOrder { get; set; } = 0;
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? FlowDiagram { get; set; }
    public string? AiEnhancedDescription { get; set; }
    public string? AiEnhancedFlowDiagram { get; set; }
    public string Status { get; set; } = "Draft";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    [JsonIgnore]
    public virtual ICollection<ProcessActivity> Activities { get; set; } = new List<ProcessActivity>();

    // DTO helpers
    [JsonIgnore]
    public int ActivitiesCount => Activities.Count;
}

/// <summary>
/// DTO for API responses - process list item
/// </summary>
public class ProcessDto
{
    public int Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? FlowDiagram { get; set; }
    public string? AiEnhancedDescription { get; set; }
    public string? AiEnhancedFlowDiagram { get; set; }
    public string Status { get; set; } = "Draft";
    public int ActivitiesCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// Request model for creating a process
/// </summary>
public class CreateProcessRequest
{
    public string SessionId { get; set; } = string.Empty;
    public string? Title { get; set; }
}

/// <summary>
/// Request model for updating a process
/// </summary>
public class UpdateProcessRequest
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? FlowDiagram { get; set; }
    public string? Status { get; set; }
}

/// <summary>
/// Request model for reordering processes
/// </summary>
public class ReorderProcessesRequest
{
    public List<int> ProcessIds { get; set; } = new();
}
