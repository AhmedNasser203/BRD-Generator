using System.Text.Json.Serialization;

namespace DocumentAiGenerator.Models;

/// <summary>
/// Screen/form field definition for an activity
/// </summary>
public class ActivityScreenField
{
    public int Id { get; set; }
    public int ActivityId { get; set; }
    public string? FieldCode { get; set; }
    public string? FieldTitle { get; set; }
    public string? FieldType { get; set; } // Text, Number, Dropdown, Date, File, Button, Checkbox
    public bool IsMandatory { get; set; } = true;
    public string? Notes { get; set; }
    public string? LinkedMessageCodes { get; set; } // Comma-separated MSG codes
    public int SortOrder { get; set; } = 0;
}

/// <summary>
/// DTO for screen field API responses
/// </summary>
public class ScreenFieldDto
{
    public int Id { get; set; }
    public int ActivityId { get; set; }
    public string? FieldCode { get; set; }
    public string? FieldTitle { get; set; }
    public string? FieldType { get; set; }
    public bool IsMandatory { get; set; }
    public string? Notes { get; set; }
    public string? LinkedMessageCodes { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>
/// Request model for batch updating screen fields
/// </summary>
public class UpdateScreenFieldsRequest
{
    public List<ScreenFieldInputDto> Fields { get; set; } = new();
}

/// <summary>
/// Input model for creating/updating a screen field
/// </summary>
public class ScreenFieldInputDto
{
    public int? Id { get; set; }
    public string? FieldCode { get; set; }
    public string? FieldTitle { get; set; }
    public string? FieldType { get; set; }
    public bool IsMandatory { get; set; } = true;
    public string? Notes { get; set; }
    public List<string>? LinkedMessageCodes { get; set; }
}
