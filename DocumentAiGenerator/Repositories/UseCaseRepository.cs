using Dapper;
using DocumentAiGenerator.Models;
using Microsoft.Data.SqlClient;

namespace DocumentAiGenerator.Repositories;

/// <summary>
/// Repository for Use Case CRUD operations using Dapper.
/// Replaces the old ProcessRepository (DocumentProcesses + ProcessActivities hierarchy).
/// UseCases are flat under a Session — no intermediate group table.
/// </summary>
public class UseCaseRepository
{
    private readonly string _connectionString;

    public UseCaseRepository(string connectionString, ILogger<UseCaseRepository> logger)
    {
        _connectionString = connectionString;
    }

    private SqlConnection GetConnection() => new(_connectionString);

    #region Use Case CRUD

    public async Task<List<UseCaseSummaryDto>> GetUseCasesBySessionIdAsync(string sessionId)
    {
        using var connection = GetConnection();
        const string sql = @"
            SELECT
                uc.Id, uc.SessionId, uc.UcCode, uc.Title, uc.UcType, uc.Role,
                uc.SortOrder, uc.Status, uc.CreatedAt, uc.UpdatedAt,
                (SELECT COUNT(*) FROM UcBusinessRules  br WHERE br.UseCaseId = uc.Id) AS BusinessRulesCount,
                (SELECT COUNT(*) FROM UcScreenFields   sf WHERE sf.UseCaseId = uc.Id) AS ScreenFieldsCount,
                (SELECT COUNT(*) FROM UcSystemMessages sm WHERE sm.UseCaseId = uc.Id) AS SystemMessagesCount
            FROM UseCases uc
            WHERE uc.SessionId = @SessionId
            ORDER BY uc.SortOrder, uc.Id";

        return (await connection.QueryAsync<UseCaseSummaryDto>(sql, new { SessionId = sessionId })).ToList();
    }

    public async Task<UseCaseDetailDto?> GetUseCaseByIdAsync(int id)
    {
        using var connection = GetConnection();
        const string sql = @"
            SELECT uc.Id, uc.SessionId, uc.UcCode, uc.Title, uc.UcType, uc.Role,
                   uc.Description, uc.Inputs, uc.Outputs, uc.IntegrationPoints,
                   uc.ReportingRequirements, uc.Notes, uc.AiEnhancedData,
                   uc.SortOrder, uc.Status, uc.CreatedAt, uc.UpdatedAt
            FROM UseCases uc
            WHERE uc.Id = @Id";

        var uc = await connection.QueryFirstOrDefaultAsync<UseCaseDetailDto>(sql, new { Id = id });
        if (uc == null) return null;

        uc.BusinessRules = (await connection.QueryAsync<UcBusinessRuleDto>(
            @"SELECT Id, UseCaseId, RuleCode, Category, RuleText, SortOrder
              FROM UcBusinessRules WHERE UseCaseId = @Id ORDER BY SortOrder",
            new { Id = id })).ToList();

        uc.ScreenFields = (await connection.QueryAsync<UcScreenFieldDtoRaw>(
            @"SELECT Id, UseCaseId, FieldCode, FieldTitle, FieldType, IsMandatory,
                     MandatoryType, Notes, LinkedMessageCodes, SortOrder
              FROM UcScreenFields WHERE UseCaseId = @Id ORDER BY SortOrder",
            new { Id = id }))
            .Select(f => new UcScreenFieldDto
            {
                Id = f.Id,
                UseCaseId = f.UseCaseId,
                FieldCode = f.FieldCode,
                FieldTitle = f.FieldTitle,
                FieldType = f.FieldType,
                IsMandatory = f.IsMandatory,
                MandatoryType = f.MandatoryType,
                Notes = f.Notes,
                LinkedMessageCodes = SplitCsv(f.LinkedMessageCodes),
                SortOrder = f.SortOrder
            }).ToList();

        uc.SystemMessages = (await connection.QueryAsync<UcSystemMessageDtoRaw>(
            @"SELECT Id, UseCaseId, MessageCode, TextAr, TextEn, MessageType,
                     Channel, LinkedFieldCodes, SortOrder
              FROM UcSystemMessages WHERE UseCaseId = @Id ORDER BY SortOrder",
            new { Id = id }))
            .Select(m => new UcSystemMessageDto
            {
                Id = m.Id,
                UseCaseId = m.UseCaseId,
                MessageCode = m.MessageCode,
                TextAr = m.TextAr,
                TextEn = m.TextEn,
                MessageType = m.MessageType,
                Channel = m.Channel,
                LinkedFieldCodes = SplitCsv(m.LinkedFieldCodes),
                SortOrder = m.SortOrder
            }).ToList();

        return uc;
    }

    public async Task<int> CreateUseCaseAsync(string sessionId, CreateUseCaseRequest request)
    {
        using var connection = GetConnection();
        const string sql = @"
            DECLARE @NextNum INT;
            SELECT @NextNum = ISNULL(MAX(CAST(SUBSTRING(UcCode, 4, 3) AS INT)), 0) + 1
            FROM UseCases WHERE SessionId = @SessionId;

            DECLARE @UcCode NVARCHAR(20);
            SET @UcCode = 'UC-' + RIGHT('000' + CAST(@NextNum AS NVARCHAR(3)), 3);

            INSERT INTO UseCases (SessionId, UcCode, Title, UcType, Role, SortOrder, Status, CreatedAt, UpdatedAt)
            VALUES (@SessionId, @UcCode, @Title, @UcType, @Role,
                    (SELECT ISNULL(MAX(SortOrder), -1) + 1 FROM UseCases WHERE SessionId = @SessionId),
                    'Draft', GETDATE(), GETDATE());
            SELECT CAST(SCOPE_IDENTITY() AS INT);";

        return await connection.ExecuteScalarAsync<int>(sql, new
        {
            SessionId = sessionId,
            Title = request.Title ?? string.Empty,
            UcType = request.UcType,
            Role = request.Role
        });
    }

    public async Task<bool> UpdateUseCaseMainDataAsync(int id, UpdateUseCaseMainDataRequest request)
    {
        using var connection = GetConnection();
        const string sql = @"
            UPDATE UseCases
            SET Title                 = ISNULL(@Title, Title),
                UcType                = ISNULL(@UcType, UcType),
                Role                  = ISNULL(@Role, Role),
                Description           = ISNULL(@Description, Description),
                Inputs                = ISNULL(@Inputs, Inputs),
                Outputs               = ISNULL(@Outputs, Outputs),
                IntegrationPoints     = ISNULL(@IntegrationPoints, IntegrationPoints),
                ReportingRequirements = ISNULL(@ReportingRequirements, ReportingRequirements),
                Notes                 = ISNULL(@Notes, Notes),
                Status                = ISNULL(@Status, Status),
                UpdatedAt             = GETDATE()
            WHERE Id = @Id";

        var affected = await connection.ExecuteAsync(sql, new
        {
            Id = id,
            request.Title, request.UcType, request.Role, request.Description,
            request.Inputs, request.Outputs, request.IntegrationPoints,
            request.ReportingRequirements, request.Notes, request.Status
        });
        return affected > 0;
    }

    public async Task<bool> SaveAiEnhancedDataAsync(int id, string aiEnhancedData)
    {
        using var connection = GetConnection();
        const string sql = @"
            UPDATE UseCases SET AiEnhancedData = @AiEnhancedData, UpdatedAt = GETDATE()
            WHERE Id = @Id";
        var affected = await connection.ExecuteAsync(sql, new { Id = id, AiEnhancedData = aiEnhancedData });
        return affected > 0;
    }

    public async Task<bool> DeleteUseCaseAsync(int id)
    {
        using var connection = GetConnection();
        const string sql = "DELETE FROM UseCases WHERE Id = @Id";
        var affected = await connection.ExecuteAsync(sql, new { Id = id });
        return affected > 0;
    }

    public async Task<bool> ReorderUseCasesAsync(string sessionId, List<int> useCaseIds)
    {
        using var connection = GetConnection();
        const string sql = @"
            DECLARE @Ids TABLE (Id INT, SortOrder INT);
            INSERT INTO @Ids (Id, SortOrder)
            SELECT value, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1
            FROM STRING_SPLIT(@IdsJson, ',');

            UPDATE uc
            SET uc.SortOrder = ids.SortOrder, uc.UpdatedAt = GETDATE()
            FROM UseCases uc
            INNER JOIN @Ids ids ON uc.Id = ids.Id
            WHERE uc.SessionId = @SessionId";

        var affected = await connection.ExecuteAsync(sql, new
        {
            SessionId = sessionId,
            IdsJson = string.Join(",", useCaseIds)
        });
        return affected > 0;
    }

    /// <summary>Validates the given UseCase Id belongs to the given session.</summary>
    public async Task<bool> BelongsToSessionAsync(int useCaseId, string sessionId)
    {
        using var connection = GetConnection();
        const string sql = "SELECT COUNT(1) FROM UseCases WHERE Id = @Id AND SessionId = @SessionId";
        return await connection.ExecuteScalarAsync<int>(sql, new { Id = useCaseId, SessionId = sessionId }) > 0;
    }

    #endregion

    #region Business Rules (Tab 2)

    public async Task<List<UcBusinessRuleDto>> GetBusinessRulesAsync(int useCaseId)
    {
        using var connection = GetConnection();
        return (await connection.QueryAsync<UcBusinessRuleDto>(
            @"SELECT Id, UseCaseId, RuleCode, Category, RuleText, SortOrder
              FROM UcBusinessRules WHERE UseCaseId = @UseCaseId ORDER BY SortOrder",
            new { UseCaseId = useCaseId })).ToList();
    }

    public async Task<int> BatchReplaceBusinessRulesAsync(int useCaseId, List<UcBusinessRuleInputDto> rules)
    {
        using var connection = GetConnection();
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();
        try
        {
            await connection.ExecuteAsync(
                "DELETE FROM UcBusinessRules WHERE UseCaseId = @UseCaseId",
                new { UseCaseId = useCaseId }, transaction);

            int count = 0;
            int sortOrder = 0;
            foreach (var rule in rules)
            {
                var code = string.IsNullOrWhiteSpace(rule.RuleCode)
                    ? $"BR-{(sortOrder + 1):D3}"
                    : rule.RuleCode;

                await connection.ExecuteAsync(@"
                    INSERT INTO UcBusinessRules (UseCaseId, RuleCode, Category, RuleText, SortOrder)
                    VALUES (@UseCaseId, @RuleCode, @Category, @RuleText, @SortOrder)",
                    new { UseCaseId = useCaseId, RuleCode = code, rule.Category, rule.RuleText, SortOrder = sortOrder++ },
                    transaction);
                count++;
            }

            transaction.Commit();
            return count;
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    #endregion

    #region Screen Fields (Tab 3)

    public async Task<List<UcScreenFieldDto>> GetScreenFieldsAsync(int useCaseId)
    {
        using var connection = GetConnection();
        return (await connection.QueryAsync<UcScreenFieldDtoRaw>(
            @"SELECT Id, UseCaseId, FieldCode, FieldTitle, FieldType, IsMandatory,
                     MandatoryType, Notes, LinkedMessageCodes, SortOrder
              FROM UcScreenFields WHERE UseCaseId = @UseCaseId ORDER BY SortOrder",
            new { UseCaseId = useCaseId }))
            .Select(f => new UcScreenFieldDto
            {
                Id = f.Id,
                UseCaseId = f.UseCaseId,
                FieldCode = f.FieldCode,
                FieldTitle = f.FieldTitle,
                FieldType = f.FieldType,
                IsMandatory = f.IsMandatory,
                MandatoryType = f.MandatoryType,
                Notes = f.Notes,
                LinkedMessageCodes = SplitCsv(f.LinkedMessageCodes),
                SortOrder = f.SortOrder
            }).ToList();
    }

    public async Task<int> BatchReplaceScreenFieldsAsync(int useCaseId, List<UcScreenFieldInputDto> fields)
    {
        using var connection = GetConnection();
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();
        try
        {
            await connection.ExecuteAsync(
                "DELETE FROM UcScreenFields WHERE UseCaseId = @UseCaseId",
                new { UseCaseId = useCaseId }, transaction);

            int count = 0;
            int sortOrder = 0;
            foreach (var field in fields)
            {
                var code = string.IsNullOrWhiteSpace(field.FieldCode)
                    ? $"FLD-{(sortOrder + 1):D3}"
                    : field.FieldCode;
                var linkedCsv = field.LinkedMessageCodes != null
                    ? string.Join(",", field.LinkedMessageCodes)
                    : null;

                await connection.ExecuteAsync(@"
                    INSERT INTO UcScreenFields
                        (UseCaseId, FieldCode, FieldTitle, FieldType, IsMandatory,
                         MandatoryType, Notes, LinkedMessageCodes, SortOrder)
                    VALUES
                        (@UseCaseId, @FieldCode, @FieldTitle, @FieldType, @IsMandatory,
                         @MandatoryType, @Notes, @LinkedMessageCodes, @SortOrder)",
                    new
                    {
                        UseCaseId = useCaseId,
                        FieldCode = code,
                        field.FieldTitle,
                        field.FieldType,
                        field.IsMandatory,
                        field.MandatoryType,
                        field.Notes,
                        LinkedMessageCodes = linkedCsv,
                        SortOrder = sortOrder++
                    }, transaction);
                count++;
            }

            transaction.Commit();
            return count;
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    #endregion

    #region System Messages (Tab 4)

    public async Task<List<UcSystemMessageDto>> GetSystemMessagesAsync(int useCaseId)
    {
        using var connection = GetConnection();
        return (await connection.QueryAsync<UcSystemMessageDtoRaw>(
            @"SELECT Id, UseCaseId, MessageCode, TextAr, TextEn, MessageType,
                     Channel, LinkedFieldCodes, SortOrder
              FROM UcSystemMessages WHERE UseCaseId = @UseCaseId ORDER BY SortOrder",
            new { UseCaseId = useCaseId }))
            .Select(m => new UcSystemMessageDto
            {
                Id = m.Id,
                UseCaseId = m.UseCaseId,
                MessageCode = m.MessageCode,
                TextAr = m.TextAr,
                TextEn = m.TextEn,
                MessageType = m.MessageType,
                Channel = m.Channel,
                LinkedFieldCodes = SplitCsv(m.LinkedFieldCodes),
                SortOrder = m.SortOrder
            }).ToList();
    }

    public async Task<int> BatchReplaceSystemMessagesAsync(int useCaseId, List<UcSystemMessageInputDto> messages)
    {
        using var connection = GetConnection();
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();
        try
        {
            await connection.ExecuteAsync(
                "DELETE FROM UcSystemMessages WHERE UseCaseId = @UseCaseId",
                new { UseCaseId = useCaseId }, transaction);

            int count = 0;
            int sortOrder = 0;
            foreach (var msg in messages)
            {
                var code = string.IsNullOrWhiteSpace(msg.MessageCode)
                    ? $"MSG-{(sortOrder + 1):D3}"
                    : msg.MessageCode;
                var linkedCsv = msg.LinkedFieldCodes != null
                    ? string.Join(",", msg.LinkedFieldCodes)
                    : null;

                await connection.ExecuteAsync(@"
                    INSERT INTO UcSystemMessages
                        (UseCaseId, MessageCode, TextAr, TextEn, MessageType,
                         Channel, LinkedFieldCodes, SortOrder)
                    VALUES
                        (@UseCaseId, @MessageCode, @TextAr, @TextEn, @MessageType,
                         @Channel, @LinkedFieldCodes, @SortOrder)",
                    new
                    {
                        UseCaseId = useCaseId,
                        MessageCode = code,
                        msg.TextAr,
                        msg.TextEn,
                        msg.MessageType,
                        msg.Channel,
                        LinkedFieldCodes = linkedCsv,
                        SortOrder = sortOrder++
                    }, transaction);
                count++;
            }

            transaction.Commit();
            return count;
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    #endregion

    #region Private helpers

    private static List<string> SplitCsv(string? csv)
        => string.IsNullOrWhiteSpace(csv)
            ? new List<string>()
            : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    // Internal raw DTOs for Dapper mapping (comma-separated list columns stored as strings)
    private class UcScreenFieldDtoRaw
    {
        public int Id { get; set; }
        public int UseCaseId { get; set; }
        public string FieldCode { get; set; } = string.Empty;
        public string FieldTitle { get; set; } = string.Empty;
        public string FieldType { get; set; } = "Text";
        public bool IsMandatory { get; set; }
        public string MandatoryType { get; set; } = "N/A";
        public string? Notes { get; set; }
        public string? LinkedMessageCodes { get; set; }
        public int SortOrder { get; set; }
    }

    private class UcSystemMessageDtoRaw
    {
        public int Id { get; set; }
        public int UseCaseId { get; set; }
        public string MessageCode { get; set; } = string.Empty;
        public string TextAr { get; set; } = string.Empty;
        public string? TextEn { get; set; }
        public string MessageType { get; set; } = "Info";
        public string Channel { get; set; } = "Screen";
        public string? LinkedFieldCodes { get; set; }
        public int SortOrder { get; set; }
    }

    #endregion
}
