// Repositories/DynamicFieldsRepository.cs - Repository for Dynamic Fields Management
using System.Data;
using Microsoft.Data.SqlClient;
using Dapper;
using DocumentAiGenerator.Models;

namespace DocumentAiGenerator.Repositories
{
    public class DynamicFieldsRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<DynamicFieldsRepository> _logger;

        public DynamicFieldsRepository(string connectionString, ILogger<DynamicFieldsRepository> logger)
        {
            _connectionString = connectionString;
            _logger = logger;
        }

        /// <summary>
        /// إنشاء حقل ديناميكي جديد
        /// </summary>
        public async Task<int> CreateDynamicFieldAsync(FieldDto dynamicField)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    INSERT INTO DynamicFields (
                        ParentFieldId, FieldCode, DisplayName, FieldType, IsRequired, SortOrder,
                        Prompt, PlaceholderText, HelpText, DefaultValue, ValidationRules, FieldOptions,
                        DataProcessingTypeId, ContentTemplate, ProcessingInstructions, 
                        MinLength, MaxLength, IsConditional, ConditionalLogic, CreatedAt, CreatedBy
                    )
                    OUTPUT INSERTED.Id
                    VALUES (
                        @ParentFieldId, @FieldCode, @DisplayName, @FieldType, @IsRequired, @SortOrder,
                        @Prompt, @PlaceholderText, @HelpText, @DefaultValue, @ValidationRules, @FieldOptions,
                        @DataProcessingTypeId, @ContentTemplate, @ProcessingInstructions,
                        @MinLength, @MaxLength, @IsConditional, @ConditionalLogic, @CreatedAt, @CreatedBy
                    )";

                var fieldId = await connection.QuerySingleAsync<int>(sql, dynamicField);

                _logger.LogInformation("Created dynamic field {FieldId} for parent field {ParentFieldId}",
                    fieldId, dynamicField.ParentFieldId);

                return fieldId;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating dynamic field for parent {ParentFieldId}", dynamicField.ParentFieldId);
                throw;
            }
        }

        

        /// <summary>
        /// الحصول على جميع الحقول الديناميكية لحقل رئيسي معين
        /// </summary>
        public async Task<List<FieldDto>> GetDynamicFieldsByParentAsync(int parentFieldId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT * FROM DynamicFields 
                    WHERE ParentFieldId = @ParentFieldId 
                    ORDER BY SortOrder";

                var fields = await connection.QueryAsync<FieldDto>(sql, new { ParentFieldId = parentFieldId });

                return fields.ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting dynamic fields for parent {ParentFieldId}", parentFieldId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على الحقل الديناميكي التالي
        /// </summary>
        public async Task<FieldDto> GetNextDynamicFieldAsync(int parentFieldId, int currentSortOrder)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT TOP 1 * FROM DynamicFields 
                    WHERE ParentFieldId = @ParentFieldId 
                    AND SortOrder > @CurrentSortOrder 
                    ORDER BY SortOrder";

                var field = await connection.QuerySingleOrDefaultAsync<FieldDto>(sql,
                    new { ParentFieldId = parentFieldId, CurrentSortOrder = currentSortOrder });

                return field;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting next dynamic field for parent {ParentFieldId}", parentFieldId);
                throw;
            }
        }

        /// <summary>
        /// فحص إذا كان الحقل ديناميكي
        /// </summary>
        public async Task<bool> IsFieldDynamicAsync(int fieldId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT COUNT(1) FROM DynamicFields 
                    WHERE Id = @FieldId";

                var count = await connection.QuerySingleAsync<int>(sql, new { FieldId = fieldId });

                return count > 0;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking if field {FieldId} is dynamic", fieldId);
                throw;
            }
        }

        /// <summary>
        /// حذف جميع الحقول الديناميكية لحقل رئيسي معين
        /// </summary>
        public async Task<bool> DeleteDynamicFieldsByParentAsync(int parentFieldId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    DELETE FROM DynamicFields 
                    WHERE ParentFieldId = @ParentFieldId";

                var rowsAffected = await connection.ExecuteAsync(sql, new { ParentFieldId = parentFieldId });

                if (rowsAffected > 0)
                {
                    _logger.LogInformation("Deleted {Count} dynamic fields for parent {ParentFieldId}",
                        rowsAffected, parentFieldId);
                }

                return rowsAffected > 0;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting dynamic fields for parent {ParentFieldId}", parentFieldId);
                throw;
            }
        }

        /// <summary>
        /// حذف حقل ديناميكي واحد
        /// </summary>
        public async Task<bool> DeleteDynamicFieldAsync(int fieldId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    DELETE FROM DynamicFields 
                    WHERE Id = @FieldId";

                var rowsAffected = await connection.ExecuteAsync(sql, new { FieldId = fieldId });

                if (rowsAffected > 0)
                {
                    _logger.LogInformation("Deleted dynamic field {FieldId}", fieldId);
                }

                return rowsAffected > 0;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting dynamic field {FieldId}", fieldId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على جميع الحقول الديناميكية لجلسة معينة
        /// </summary>
        public async Task<List<DynamicFieldWithParentInfo>> GetSessionDynamicFieldsAsync(string sessionId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT 
                        df.*,
                        f.SectionId as ParentSectionId,
                        f.FieldCode as ParentFieldCode,
                        f.DisplayName as ParentDisplayName
                    FROM DynamicFields df
                    INNER JOIN Fields f ON df.ParentFieldId = f.Id
                    INNER JOIN Sections s ON f.SectionId = s.Id
                    INNER JOIN Sessions sess ON JSON_VALUE(sess.SelectedSections, '$') LIKE '%' + CAST(s.Id AS VARCHAR) + '%'
                    WHERE sess.SessionId = @SessionId
                    ORDER BY f.SortOrder, df.SortOrder";

                var fields = await connection.QueryAsync<DynamicFieldWithParentInfo>(sql, new { SessionId = sessionId });

                return fields.ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting session dynamic fields for session {SessionId}", sessionId);
                throw;
            }
        }

        /// <summary>
        /// إعادة ترتيب الحقول الديناميكية
        /// </summary>
        public async Task<bool> ReorderDynamicFieldsAsync(int parentFieldId, List<int> fieldIds)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    UPDATE DynamicFields 
                    SET SortOrder = @SortOrder, UpdatedAt = @UpdatedAt
                    WHERE Id = @FieldId AND ParentFieldId = @ParentFieldId";

                var updateParams = fieldIds.Select((fieldId, index) => new
                {
                    FieldId = fieldId,
                    ParentFieldId = parentFieldId,
                    SortOrder = index + 1,
                    UpdatedAt = DateTime.UtcNow
                });

                var rowsAffected = await connection.ExecuteAsync(sql, updateParams);

                _logger.LogInformation("Reordered {Count} dynamic fields for parent {ParentFieldId}",
                    rowsAffected, parentFieldId);

                return rowsAffected == fieldIds.Count;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reordering dynamic fields for parent {ParentFieldId}", parentFieldId);
                throw;
            }
        }
    }
}