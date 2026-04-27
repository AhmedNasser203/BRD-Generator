using Dapper;
using DocumentAiGenerator.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace DocumentAiGenerator.Repositories;

/// <summary>
/// Repository for loading enhanced AI prompts from Fields table
/// </summary>
public class PromptRepository
{
    private readonly string _connectionString;
    private readonly ILogger<PromptRepository> _logger;

    public PromptRepository(string connectionString, ILogger<PromptRepository> logger)
    {
        _connectionString = connectionString;
        _logger = logger;
    }

    private SqlConnection GetConnection() => new(_connectionString);

    /// <summary>
    /// Get enhanced prompt configuration for a specific field
    /// </summary>
    public async Task<FieldPromptConfig?> GetFieldPromptAsync(string fieldCode)
    {
        using var connection = GetConnection();
        const string sql = @"
            SELECT sf.Id, sf.FieldCode, sf.DisplayName, sf.EnhancedPrompt, sf.ModelHint,
                   sf.ExampleOutput, sf.OutputFormat, sf.ValidationRules, sf.Prompt as OriginalPrompt
            FROM Fields sf
            WHERE sf.FieldCode = @FieldCode";

        var result = await connection.QueryFirstOrDefaultAsync<FieldPromptConfig>(sql, new { FieldCode = fieldCode });

        if (result == null)
        {
            _logger.LogWarning("No prompt configuration found for field {FieldCode}", fieldCode);
        }

        return result;
    }

    /// <summary>
    /// Get enhanced prompts for all fields in a section
    /// </summary>
    public async Task<List<FieldPromptConfig>> GetSectionPromptsAsync(int sectionId)
    {
        using var connection = GetConnection();
        const string sql = @"
            SELECT sf.Id, sf.FieldCode, sf.DisplayName, sf.EnhancedPrompt, sf.ModelHint,
                   sf.ExampleOutput, sf.OutputFormat, sf.ValidationRules, sf.Prompt as OriginalPrompt
            FROM Fields sf
            WHERE sf.SectionId = @SectionId AND sf.EnhancedPrompt IS NOT NULL
            ORDER BY sf.SortOrder";

        var results = await connection.QueryAsync<FieldPromptConfig>(sql, new { SectionId = sectionId });
        return results.ToList();
    }

    /// <summary>
    /// Update enhanced prompt for a field (admin operation)
    /// </summary>
    public async Task<bool> UpdateFieldPromptAsync(string fieldCode, FieldPromptUpdateRequest request)
    {
        using var connection = GetConnection();
        const string sql = @"
            UPDATE Fields
            SET EnhancedPrompt = @EnhancedPrompt,
                ModelHint = @ModelHint,
                ExampleOutput = @ExampleOutput,
                OutputFormat = @OutputFormat,
                ValidationRules = @ValidationRules
            WHERE FieldCode = @FieldCode";

        var affected = await connection.ExecuteAsync(sql, new
        {
            FieldCode = fieldCode,
            request.EnhancedPrompt,
            request.ModelHint,
            request.ExampleOutput,
            request.OutputFormat,
            request.ValidationRules
        });

        if (affected > 0)
        {
            _logger.LogInformation("Updated prompt for field {FieldCode}", fieldCode);
        }
        else
        {
            _logger.LogWarning("No field found with code {FieldCode} to update prompt", fieldCode);
        }

        return affected > 0;
    }

    /// <summary>
    /// Get all fields that have enhanced prompts configured
    /// </summary>
    public async Task<List<FieldPromptConfig>> GetAllEnhancedPromptsAsync()
    {
        using var connection = GetConnection();
        const string sql = @"
            SELECT sf.Id, sf.FieldCode, sf.DisplayName, sf.EnhancedPrompt, sf.ModelHint,
                   sf.ExampleOutput, sf.OutputFormat, sf.ValidationRules, sf.Prompt as OriginalPrompt
            FROM Fields sf
            WHERE sf.EnhancedPrompt IS NOT NULL
            ORDER BY sf.FieldCode";

        var results = await connection.QueryAsync<FieldPromptConfig>(sql);
        return results.ToList();
    }

    /// <summary>
    /// Get all fields (with or without enhanced prompts) for admin tree view
    /// </summary>
    public async Task<List<FieldPromptConfig>> GetAllFieldPromptsAsync()
    {
        using var connection = GetConnection();
        const string sql = @"
            SELECT sf.Id, sf.FieldCode, sf.DisplayName, sf.EnhancedPrompt, sf.ModelHint,
                   sf.ExampleOutput, sf.OutputFormat, sf.ValidationRules, sf.Prompt as OriginalPrompt
            FROM Fields sf
            WHERE sf.FieldCode IS NOT NULL AND sf.FieldCode <> ''
            ORDER BY sf.SortOrder, sf.FieldCode";

        var results = await connection.QueryAsync<FieldPromptConfig>(sql);
        return results.ToList();
    }
}

/// <summary>
/// Configuration for a field's AI prompt
/// </summary>
public class FieldPromptConfig
{
    public int Id { get; set; }
    public string FieldCode { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? EnhancedPrompt { get; set; }
    public string ModelHint { get; set; } = "light"; // "light" or "heavy"
    public string? ExampleOutput { get; set; }
    public string OutputFormat { get; set; } = "text"; // text, list, table, mermaid, json
    public string? ValidationRules { get; set; } // JSON
    public string OriginalPrompt { get; set; } = string.Empty;
}

/// <summary>
/// Request to update a field's prompt configuration
/// </summary>
public class FieldPromptUpdateRequest
{
    public string? EnhancedPrompt { get; set; }
    public string ModelHint { get; set; } = "light";
    public string? ExampleOutput { get; set; }
    public string OutputFormat { get; set; } = "text";
    public string? ValidationRules { get; set; }
}
