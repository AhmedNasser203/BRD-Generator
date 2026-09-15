using System.Text.Json.Serialization;

namespace DocumentAiGenerator.Models;

/// <summary>
/// System message associated with an activity
/// </summary>
public class ActivitySystemMessage
{
    public int Id { get; set; }
    public int ActivityId { get; set; }
    public string? MessageCode { get; set; }
    public string? MessageText { get; set; }
    public string? MessageType { get; set; } // Success, Error, Warning, Info
    public string? Channel { get; set; } // Screen, Email, SMS, Screen+Email
    public int SortOrder { get; set; } = 0;
}

/// <summary>
/// DTO for system message API responses
/// </summary>
public class SystemMessageDto
{
    public int Id { get; set; }
    public int ActivityId { get; set; }
    public string? MessageCode { get; set; }
    public string? MessageText { get; set; }
    public string? MessageType { get; set; }
    public string? Channel { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>
/// Request model for batch updating system messages
/// </summary>
public class UpdateSystemMessagesRequest
{
    public List<SystemMessageInputDto> Messages { get; set; } = new();
}

/// <summary>
/// Input model for creating/updating a system message
/// </summary>
public class SystemMessageInputDto
{
    public int? Id { get; set; }
    public string? MessageCode { get; set; }
    public string? MessageText { get; set; }
    public string? MessageType { get; set; }
    public string? Channel { get; set; }
}
