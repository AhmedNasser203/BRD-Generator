using Dapper;
using Microsoft.Data.SqlClient;
using DocumentAiGenerator.Models;

namespace DocumentAiGenerator.Repositories
{
    public class AiInteractionLog
    {
        public long Id { get; set; }
        public int SessionId { get; set; }
        public string? FieldCode { get; set; }
        public string OperationType { get; set; } = string.Empty;
        public string ModelUsed { get; set; } = string.Empty;
        public string PromptSent { get; set; } = string.Empty;
        public string? ResponseReceived { get; set; }
        public int? InputTokens { get; set; }
        public int? OutputTokens { get; set; }
        public int ProcessingTimeMs { get; set; }
        public bool Success { get; set; }
        public string? ErrorMessage { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class AiLogRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<AiLogRepository> _logger;

        public AiLogRepository(string connectionString, ILogger<AiLogRepository> logger)
        {
            _connectionString = connectionString;
            _logger = logger;
        }

        public async Task<long> InsertLogAsync(AiInteractionLog log)
        {
            const string sql = @"
                INSERT INTO AiInteractionLogs
                    (SessionId, FieldCode, OperationType, ModelUsed, PromptSent, ResponseReceived,
                     InputTokens, OutputTokens, ProcessingTimeMs, Success, ErrorMessage, CreatedAt)
                OUTPUT INSERTED.Id
                VALUES
                    (@SessionId, @FieldCode, @OperationType, @ModelUsed, @PromptSent, @ResponseReceived,
                     @InputTokens, @OutputTokens, @ProcessingTimeMs, @Success, @ErrorMessage, @CreatedAt)";

            try
            {
                using var connection = new SqlConnection(_connectionString);
                return await connection.ExecuteScalarAsync<long>(sql, log);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to insert AI interaction log for session {SessionId}", log.SessionId);
                return -1;
            }
        }

        public async Task<IEnumerable<AiInteractionLog>> GetLogsBySessionAsync(int sessionId)
        {
            const string sql = @"
                SELECT * FROM AiInteractionLogs
                WHERE SessionId = @SessionId
                ORDER BY CreatedAt DESC";

            using var connection = new SqlConnection(_connectionString);
            return await connection.QueryAsync<AiInteractionLog>(sql, new { SessionId = sessionId });
        }
    }
}
