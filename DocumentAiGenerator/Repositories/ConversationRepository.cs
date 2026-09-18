using Dapper;
using DocumentAiGenerator.Models;
using Microsoft.Data.SqlClient;

namespace DocumentAiGenerator.Repositories;

/// <summary>Conversation messages and gathering state for the conversational BRS builder (006).</summary>
public class ConversationRepository
{
    private const string MessageColumns = "Id, SessionId, Scope, SectionCode, Role, Content, PayloadJson, LatencyMs, CreatedAt";

    private readonly string _connectionString;
    private readonly ILogger<ConversationRepository> _logger;

    public ConversationRepository(string connectionString, ILogger<ConversationRepository> logger)
    {
        _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        _logger = logger;
    }

    private SqlConnection GetConnection() => new(_connectionString);

    // ── Session state ────────────────────────────────────────────────────────

    public async Task<ConversationSessionRow?> GetSessionAsync(string sessionId, string userId)
    {
        using var connection = GetConnection();
        return await connection.QueryFirstOrDefaultAsync<ConversationSessionRow>(@"
            SELECT SessionId, UserId, TemplateId, ProjectName, CreationMode, GatheringState
            FROM Sessions
            WHERE SessionId = @SessionId AND UserId = @UserId",
            new { SessionId = sessionId, UserId = userId });
    }

    public async Task<string?> GetGatheringStateAsync(string sessionId)
    {
        using var connection = GetConnection();
        return await connection.QueryFirstOrDefaultAsync<string?>(
            "SELECT GatheringState FROM Sessions WHERE SessionId = @SessionId",
            new { SessionId = sessionId });
    }

    public async Task UpdateGatheringStateAsync(string sessionId, string json)
    {
        using var connection = GetConnection();
        await connection.ExecuteAsync(
            "UPDATE Sessions SET GatheringState = @Json, LastUpdated = GETUTCDATE() WHERE SessionId = @SessionId",
            new { SessionId = sessionId, Json = json });
    }

    public async Task SetCreationModeAsync(string sessionId, string creationMode)
    {
        using var connection = GetConnection();
        await connection.ExecuteAsync(
            "UPDATE Sessions SET CreationMode = @CreationMode WHERE SessionId = @SessionId",
            new { SessionId = sessionId, CreationMode = creationMode });
    }

    // ── Messages ─────────────────────────────────────────────────────────────

    public async Task<ConversationMessageDto> AddMessageAsync(ConversationMessageDto message)
    {
        try
        {
            using var connection = GetConnection();
            return await connection.QuerySingleAsync<ConversationMessageDto>($@"
                INSERT INTO ConversationMessages (SessionId, Scope, SectionCode, Role, Content, PayloadJson, LatencyMs)
                OUTPUT INSERTED.Id, INSERTED.SessionId, INSERTED.Scope, INSERTED.SectionCode, INSERTED.Role,
                       INSERTED.Content, INSERTED.PayloadJson, INSERTED.LatencyMs, INSERTED.CreatedAt
                VALUES (@SessionId, @Scope, @SectionCode, @Role, @Content, @PayloadJson, @LatencyMs)",
                message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error adding {Role} conversation message for session {SessionId}", message.Role, message.SessionId);
            throw;
        }
    }

    /// <summary>
    /// Messages of one scope in chronological order. <paramref name="sectionCode"/> filters by section when given;
    /// <paramref name="takeLast"/> keeps only the most recent messages.
    /// </summary>
    public async Task<List<ConversationMessageDto>> GetMessagesAsync(
        string sessionId, string scope, string? sectionCode = null, int? takeLast = null)
    {
        using var connection = GetConnection();
        return (await connection.QueryAsync<ConversationMessageDto>($@"
            SELECT {MessageColumns} FROM (
                SELECT TOP (@Take) {MessageColumns}
                FROM ConversationMessages
                WHERE SessionId = @SessionId AND Scope = @Scope
                  AND (@SectionCode IS NULL OR SectionCode = @SectionCode)
                ORDER BY Id DESC
            ) recent
            ORDER BY Id",
            new { SessionId = sessionId, Scope = scope, SectionCode = sectionCode, Take = takeLast ?? int.MaxValue })).ToList();
    }

    public async Task DeleteMessageAsync(string sessionId, long messageId)
    {
        using var connection = GetConnection();
        await connection.ExecuteAsync(
            "DELETE FROM ConversationMessages WHERE SessionId = @SessionId AND Id = @Id",
            new { SessionId = sessionId, Id = messageId });
    }
}
