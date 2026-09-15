using Dapper;
using DocumentAiGenerator.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace DocumentAiGenerator.Repositories;

/// <summary>
/// Repository for process and activity CRUD operations using Dapper
/// </summary>
public class ProcessRepository
{
    private readonly string _connectionString;

    public ProcessRepository(string connectionString, ILogger<ProcessRepository> logger)
    {
        _connectionString = connectionString;
    }

    private SqlConnection GetConnection() => new(_connectionString);

    #region Process Operations

    public async Task<List<ProcessDto>> GetProcessesBySessionIdAsync(string sessionId)
    {
        using var connection = GetConnection();
        const string sql = @"
            SELECT p.Id, p.SessionId, p.SortOrder, p.Title, p.Description,
                   p.FlowDiagram, p.AiEnhancedDescription, p.AiEnhancedFlowDiagram,
                   p.Status, p.CreatedAt, p.UpdatedAt,
                   (SELECT COUNT(*) FROM ProcessActivities pa WHERE pa.ProcessId = p.Id) AS ActivitiesCount
            FROM DocumentProcesses p
            WHERE p.SessionId = @SessionId
            ORDER BY p.SortOrder";

        try
        {
            return (await connection.QueryAsync<ProcessDto>(sql, new { SessionId = sessionId })).ToList();
        }
        catch (SqlException ex) when (ex.Number == 208)
        {
            // Table missing on this DB schema — feature disabled, return no processes.
            return new List<ProcessDto>();
        }
    }

    public async Task<ProcessDto?> GetProcessByIdAsync(int id)
    {
        using var connection = GetConnection();
        const string sql = @"
            SELECT p.Id, p.SessionId, p.SortOrder, p.Title, p.Description,
                   p.FlowDiagram, p.AiEnhancedDescription, p.AiEnhancedFlowDiagram,
                   p.Status, p.CreatedAt, p.UpdatedAt,
                   (SELECT COUNT(*) FROM ProcessActivities pa WHERE pa.ProcessId = p.Id) AS ActivitiesCount
            FROM DocumentProcesses p
            WHERE p.Id = @Id";

        return await connection.QueryFirstOrDefaultAsync<ProcessDto>(sql, new { Id = id });
    }

    public async Task<int> CreateProcessAsync(string sessionId, string? title)
    {
        using var connection = GetConnection();
        const string sql = @"
            INSERT INTO DocumentProcesses (SessionId, SortOrder, Title, Status, CreatedAt, UpdatedAt)
            VALUES (@SessionId,
                    (SELECT ISNULL(MAX(SortOrder), -1) + 1 FROM DocumentProcesses WHERE SessionId = @SessionId),
                    @Title, 'Draft', GETDATE(), GETDATE());
            SELECT CAST(SCOPE_IDENTITY() AS INT);";

        return await connection.ExecuteScalarAsync<int>(sql, new { SessionId = sessionId, Title = title });
    }

    public async Task<bool> UpdateProcessAsync(int id, UpdateProcessRequest request)
    {
        using var connection = GetConnection();
        const string sql = @"
            UPDATE DocumentProcesses
            SET Title = ISNULL(@Title, Title),
                Description = ISNULL(@Description, Description),
                FlowDiagram = ISNULL(@FlowDiagram, FlowDiagram),
                Status = ISNULL(@Status, Status),
                UpdatedAt = GETDATE()
            WHERE Id = @Id";

        var affected = await connection.ExecuteAsync(sql, new { Id = id, request.Title, request.Description, request.FlowDiagram, request.Status });
        return affected > 0;
    }

    public async Task<bool> DeleteProcessAsync(int id)
    {
        using var connection = GetConnection();
        const string sql = "DELETE FROM DocumentProcesses WHERE Id = @Id";
        var affected = await connection.ExecuteAsync(sql, new { Id = id });
        return affected > 0;
    }

    public async Task<bool> ReorderProcessesAsync(string sessionId, List<int> processIds)
    {
        using var connection = GetConnection();
        const string sql = @"
            DECLARE @ProcessIds TABLE (Id INT, SortOrder INT);
            INSERT INTO @ProcessIds (Id, SortOrder)
            SELECT value, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1
            FROM STRING_SPLIT(@ProcessIdsJson, ',');

            UPDATE p SET p.SortOrder = ps.SortOrder, p.UpdatedAt = GETDATE()
            FROM DocumentProcesses p
            INNER JOIN @ProcessIds ps ON p.Id = ps.Id
            WHERE p.SessionId = @SessionId";

        var affected = await connection.ExecuteAsync(sql, new
        {
            SessionId = sessionId,
            ProcessIdsJson = string.Join(",", processIds)
        });
        return affected > 0;
    }

    #endregion

    #region Activity Operations

    public async Task<List<ActivityDto>> GetActivitiesByProcessIdAsync(int processId)
    {
        using var connection = GetConnection();
        const string sql = @"
            SELECT a.Id, a.ProcessId, a.ActivityCode, a.Title, a.Role, a.Inputs, a.Outputs,
                   a.Description, a.IntegrationPoints, a.ReportingRequirements, a.Notes,
                   a.SortOrder, a.Status,
                   (SELECT COUNT(*) FROM ActivityBusinessRules br WHERE br.ActivityId = a.Id) AS BusinessRulesCount,
                   (SELECT COUNT(*) FROM ActivityScreenFields sf WHERE sf.ActivityId = a.Id) AS ScreenFieldsCount,
                   (SELECT COUNT(*) FROM ActivitySystemMessages sm WHERE sm.ActivityId = a.Id) AS SystemMessagesCount
            FROM ProcessActivities a
            WHERE a.ProcessId = @ProcessId
            ORDER BY a.SortOrder";

        return (await connection.QueryAsync<ActivityDto>(sql, new { ProcessId = processId })).ToList();
    }

    public async Task<ActivityDetailDto?> GetActivityWithDetailsAsync(int id)
    {
        using var connection = GetConnection();
        const string sql = @"
            SELECT a.Id, a.ProcessId, a.ActivityCode, a.Title, a.Role, a.Inputs, a.Outputs,
                   a.Description, a.IntegrationPoints, a.ReportingRequirements, a.Notes,
                   a.SortOrder, a.Status, a.AiEnhancedData, a.CreatedAt, a.UpdatedAt
            FROM ProcessActivities a WHERE a.Id = @Id";

        var activity = await connection.QueryFirstOrDefaultAsync<ActivityDetailDto>(sql, new { Id = id });
        if (activity == null) return null;

        // Load child entities
        activity.BusinessRules = (await connection.QueryAsync<BusinessRuleDto>(
            "SELECT Id, ActivityId, RuleCode, RuleText, SortOrder FROM ActivityBusinessRules WHERE ActivityId = @Id ORDER BY SortOrder",
            new { Id = id })).ToList();

        activity.ScreenFields = (await connection.QueryAsync<ScreenFieldDto>(
            "SELECT Id, ActivityId, FieldCode, FieldTitle, FieldType, IsMandatory, Notes, LinkedMessageCodes, SortOrder FROM ActivityScreenFields WHERE ActivityId = @Id ORDER BY SortOrder",
            new { Id = id })).ToList();

        activity.SystemMessages = (await connection.QueryAsync<SystemMessageDto>(
            "SELECT Id, ActivityId, MessageCode, MessageText, MessageType, Channel, SortOrder FROM ActivitySystemMessages WHERE ActivityId = @Id ORDER BY SortOrder",
            new { Id = id })).ToList();

        return activity;
    }

    public async Task<int> CreateActivityAsync(int processId, CreateActivityRequest request)
    {
        using var connection = GetConnection();
        const string sql = @"
            DECLARE @NextNum INT;
            SELECT @NextNum = ISNULL(MAX(CAST(SUBSTRING(ActivityCode, 5, 3) AS INT)), 0) + 1
            FROM ProcessActivities WHERE ProcessId = @ProcessId;

            DECLARE @ActivityCode NVARCHAR(20);
            SET @ActivityCode = 'ACT-' + RIGHT('000' + CAST(@NextNum AS NVARCHAR(3)), 3);

            INSERT INTO ProcessActivities (ProcessId, ActivityCode, Title, Role, SortOrder, Status, CreatedAt, UpdatedAt)
            VALUES (@ProcessId, @ActivityCode, @Title, @Role,
                    (SELECT ISNULL(MAX(SortOrder), -1) + 1 FROM ProcessActivities WHERE ProcessId = @ProcessId),
                    'Draft', GETDATE(), GETDATE());
            SELECT CAST(SCOPE_IDENTITY() AS INT);";

        return await connection.ExecuteScalarAsync<int>(sql, new { ProcessId = processId, request.Title, request.Role });
    }

    public async Task<bool> UpdateActivityAsync(int id, UpdateActivityRequest request)
    {
        using var connection = GetConnection();
        const string sql = @"
            UPDATE ProcessActivities
            SET Title = ISNULL(@Title, Title),
                Role = ISNULL(@Role, Role),
                Inputs = ISNULL(@Inputs, Inputs),
                Outputs = ISNULL(@Outputs, Outputs),
                Description = ISNULL(@Description, Description),
                IntegrationPoints = ISNULL(@IntegrationPoints, IntegrationPoints),
                ReportingRequirements = ISNULL(@ReportingRequirements, ReportingRequirements),
                Notes = ISNULL(@Notes, Notes),
                Status = ISNULL(@Status, Status),
                UpdatedAt = GETDATE()
            WHERE Id = @Id";

        var affected = await connection.ExecuteAsync(sql, new { Id = id, request.Title, request.Role, request.Inputs, request.Outputs, request.Description, request.IntegrationPoints, request.ReportingRequirements, request.Notes, request.Status });
        return affected > 0;
    }

    public async Task<bool> DeleteActivityAsync(int id)
    {
        using var connection = GetConnection();
        const string sql = "DELETE FROM ProcessActivities WHERE Id = @Id";
        var affected = await connection.ExecuteAsync(sql, new { Id = id });
        return affected > 0;
    }

    public async Task<bool> ReorderActivitiesAsync(int processId, List<int> activityIds)
    {
        using var connection = GetConnection();
        var sql = @"
            DECLARE @ActivityIds TABLE (Id INT, SortOrder INT);
            INSERT INTO @ActivityIds (Id, SortOrder)
            SELECT value, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1
            FROM STRING_SPLIT(@ActivityIdsJson, ',');

            UPDATE a SET a.SortOrder = ais.SortOrder, a.UpdatedAt = GETDATE()
            FROM ProcessActivities a
            INNER JOIN @ActivityIds ais ON a.Id = ais.Id
            WHERE a.ProcessId = @ProcessId";

        var affected = await connection.ExecuteAsync(sql, new
        {
            ProcessId = processId,
            ActivityIdsJson = string.Join(",", activityIds)
        });

        // Re-number activity codes after reorder
        await RenumberActivityCodesAsync(processId);
        return affected > 0;
    }

    private async Task RenumberActivityCodesAsync(int processId)
    {
        using var connection = GetConnection();
        var sql = @"
            UPDATE pa
            SET ActivityCode = 'ACT-' + RIGHT('000' + CAST(RowNum AS NVARCHAR(3)), 3),
                UpdatedAt = GETDATE()
            FROM ProcessActivities pa
            INNER JOIN (
                SELECT Id, ROW_NUMBER() OVER (ORDER BY SortOrder) AS RowNum
                FROM ProcessActivities WHERE ProcessId = @ProcessId
            ) numbered ON pa.Id = numbered.Id
            WHERE pa.ProcessId = @ProcessId";

        await connection.ExecuteAsync(sql, new { ProcessId = processId });
    }

    #endregion

    #region Batch Child Entity Operations

    public async Task<int> UpdateBusinessRulesBatchAsync(int activityId, List<BusinessRuleInputDto> rules)
    {
        using var connection = GetConnection();
        using var transaction = connection.BeginTransaction();
        try
        {
            // Delete existing rules
            await connection.ExecuteAsync("DELETE FROM ActivityBusinessRules WHERE ActivityId = @ActivityId",
                new { ActivityId = activityId }, transaction);

            // Insert new rules
            int count = 0;
            foreach (var rule in rules.Select((r, i) => new { r.RuleCode, r.RuleText, SortOrder = i }))
            {
                await connection.ExecuteAsync(@"
                    INSERT INTO ActivityBusinessRules (ActivityId, RuleCode, RuleText, SortOrder)
                    VALUES (@ActivityId, @RuleCode, @RuleText, @SortOrder)",
                    new { ActivityId = activityId, rule.RuleCode, rule.RuleText, rule.SortOrder }, transaction);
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

    public async Task<int> UpdateScreenFieldsBatchAsync(int activityId, List<ScreenFieldInputDto> fields)
    {
        using var connection = GetConnection();
        using var transaction = connection.BeginTransaction();
        try
        {
            await connection.ExecuteAsync("DELETE FROM ActivityScreenFields WHERE ActivityId = @ActivityId",
                new { ActivityId = activityId }, transaction);

            int count = 0;
            foreach (var field in fields.Select((f, i) => new {
                f.FieldCode, f.FieldTitle, f.FieldType, f.IsMandatory, f.Notes,
                LinkedMessages = f.LinkedMessageCodes != null ? string.Join(",", f.LinkedMessageCodes) : null,
                SortOrder = i
            }))
            {
                await connection.ExecuteAsync(@"
                    INSERT INTO ActivityScreenFields (ActivityId, FieldCode, FieldTitle, FieldType, IsMandatory, Notes, LinkedMessageCodes, SortOrder)
                    VALUES (@ActivityId, @FieldCode, @FieldTitle, @FieldType, @IsMandatory, @Notes, @LinkedMessages, @SortOrder)",
                    new { ActivityId = activityId, field.FieldCode, field.FieldTitle, field.FieldType,
                          field.IsMandatory, field.Notes, field.LinkedMessages, field.SortOrder }, transaction);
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

    public async Task<int> UpdateSystemMessagesBatchAsync(int activityId, List<SystemMessageInputDto> messages)
    {
        using var connection = GetConnection();
        using var transaction = connection.BeginTransaction();
        try
        {
            await connection.ExecuteAsync("DELETE FROM ActivitySystemMessages WHERE ActivityId = @ActivityId",
                new { ActivityId = activityId }, transaction);

            int count = 0;
            foreach (var msg in messages.Select((m, i) => new { m.MessageCode, m.MessageText, m.MessageType, m.Channel, SortOrder = i }))
            {
                await connection.ExecuteAsync(@"
                    INSERT INTO ActivitySystemMessages (ActivityId, MessageCode, MessageText, MessageType, Channel, SortOrder)
                    VALUES (@ActivityId, @MessageCode, @MessageText, @MessageType, @Channel, @SortOrder)",
                    new { ActivityId = activityId, msg.MessageCode, msg.MessageText, msg.MessageType, msg.Channel, msg.SortOrder }, transaction);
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
}
