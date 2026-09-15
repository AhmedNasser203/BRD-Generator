// Repositories/TemplateRepository.cs
using System.Data;
using Microsoft.Data.SqlClient;
using Dapper;
using DocumentAiGenerator.Models;
using System.Text.Json;

namespace DocumentAiGenerator.Repositories
{
    public class TemplateRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<TemplateRepository> _logger;

        public TemplateRepository(string connectionString, ILogger<TemplateRepository> logger = null)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _logger = logger;
        }

        /// <summary>
        /// الحصول على جميع أنواع الوثائق النشطة
        /// </summary>
        public async Task<List<TemplateDto>> GetActiveTemplatesAsync()
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT 
                        dt.Id,
                        dt.Code,
                        dt.DisplayName,
                        dt.Description,
                        dt.Icon,
                        dt.Color,
                        dt.IsActive,
                        COUNT(t.Id) as SectionsCount
                    FROM Templates dt
                    LEFT JOIN Sections t ON dt.Id = t.TemplateId AND t.IsActive = 1
                    WHERE dt.IsActive = 1
                    GROUP BY dt.Id, dt.Code, dt.DisplayName, dt.Description, dt.Icon, dt.Color, dt.IsActive, dt.SortOrder
                    ORDER BY dt.SortOrder, dt.DisplayName";

                var templates = await connection.QueryAsync<TemplateDto>(sql);

                _logger?.LogInformation("Retrieved {Count} active document types", templates.Count());

                return templates.ToList();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving active document types");
                throw;
            }
        }

        /// <summary>
        /// الحصول على نوع وثيقة بالمعرف
        /// </summary>
        public async Task<Template> GetTemplateAsync(int id)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT * FROM Templates 
                    WHERE Id = @Id";

                var template = await connection.QuerySingleOrDefaultAsync<Template>(sql, new { Id = id });

                return template;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving document type {TemplateId}", id);
                throw;
            }
        }

        /// <summary>
        /// الحصول على قوالب نوع وثيقة معين
        /// </summary>
        public async Task<List<SectionDto>> GetSectionsByTemplateAsync(int templateId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT
                        t.Id,
                        t.TemplateId,
                        t.Code,
                        t.DisplayName,
                        t.Description,
                        t.SectionType,
                        t.IsRequired,
                        t.IsActive,
                        t.SortOrder,
                        COUNT(f.Id) as FieldCount
                    FROM Sections t
                    LEFT JOIN Fields f ON t.Id = f.SectionId
                    WHERE t.TemplateId = @TemplateId AND t.IsActive = 1
                    GROUP BY t.Id, t.TemplateId, t.Code, t.DisplayName, t.Description,
                             t.SectionType, t.IsRequired, t.IsActive, t.SortOrder
                    ORDER BY t.SortOrder, t.DisplayName";

                var sections = await connection.QueryAsync<SectionDto>(sql, new { TemplateId = templateId });

                _logger?.LogInformation("Retrieved {Count} sections for document type {TemplateId}",
                    sections.Count(), templateId);

                return sections.ToList();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving sections for document type {TemplateId}", templateId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على قالب بالمعرف
        /// </summary>
        public async Task<Section> GetSectionAsync(int id)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT * FROM Sections 
                    WHERE Id = @Id";

                var section = await connection.QuerySingleOrDefaultAsync<Section>(sql, new { Id = id });

                return section;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving section {SectionId}", id);
                throw;
            }
        }

        /// <summary>
        /// الحصول على قالب مع الحقول
        /// </summary>
        public async Task<Section> GetSectionWithFieldsAsync(int id)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sectionSql = @"
                    SELECT * FROM Sections 
                    WHERE Id = @Id";

                const string fieldsSql = @"
                    SELECT * FROM Fields 
                    WHERE SectionId = @SectionId 
                    ORDER BY SortOrder, DisplayName";

                var section = await connection.QuerySingleOrDefaultAsync<Section>(sectionSql, new { Id = id });

                if (section != null)
                {
                    var fields = await connection.QueryAsync<FieldDto>(fieldsSql, new { SectionId = id });
                    section.Fields = fields.ToList();
                }

                return section;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving section with fields {SectionId}", id);
                throw;
            }
        }

        public async Task<List<FieldDto>> GetFieldsAsync(int sectionId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var sql = @"
                    SELECT
                        Id, 
                        SectionId, 
                        FieldCode,
                        DisplayName, 
                        FieldType,
                        IsRequired, 
                        SortOrder,
                        Prompt,
                        PlaceholderText,
                        HelpText, 
                        ValidationRules, 
                        FieldOptions, 
                        DefaultValue,
                        DataProcessingTypeId, 
                        ProcessingInstructions, 
                        CreatedAt
                    FROM Fields 
                    WHERE SectionId = @SectionId
                    ORDER BY SortOrder";

                var fields = await connection.QueryAsync<FieldDto>(sql, new { SectionId = sectionId });

                // Parse JSON fields
                foreach (var field in fields)
                {
                    if (!string.IsNullOrEmpty(field.ValidationRules?.ToString()))
                    {
                        try
                        {
                            field.ValidationRules = field.ValidationRules;
                        }
                        catch (JsonException ex)
                        {
                            _logger.LogWarning(ex, "Failed to parse ValidationRules JSON for field {FieldId}", field.FieldId);
                            field.ValidationRules = null;
                        }

                    }

                    if (!string.IsNullOrEmpty(field.FieldOptions?.ToString()))
                    {
                        try
                        {
                            field.FieldOptions = field.FieldOptions;
                        }
                        catch (JsonException ex)
                        {
                            _logger.LogWarning(ex, "Failed to parse FieldOptions JSON for field {FieldId}", field.FieldId);
                            field.FieldOptions = null;
                        }
                    }
                }

                return fields.ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving fields for section {SectionId}", sectionId);
                throw;
            }
        }

        public async Task<FieldDto> GetFieldAsync(int fieldId, bool isDynamic)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var fieldDto = await connection.QueryFirstOrDefaultAsync<FieldDto>(
                     "[dbo].[GetFieldDataParentOrDynamic]",
                     new { FieldId = fieldId, IsDynamic = isDynamic },
                     commandType: CommandType.StoredProcedure);
                return fieldDto;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving section field {FieldId}", fieldId);
                throw;
            }
        }


    }

}