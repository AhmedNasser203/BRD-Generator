using Dapper;
using Microsoft.Data.SqlClient;

namespace DocumentAiGenerator.Repositories
{
    public class AiQueueItem
    {
        public int Id { get; set; }
        public int SessionId { get; set; }
        public string FieldCode { get; set; } = string.Empty;
        public string OriginalValue { get; set; } = string.Empty;
        public int ProcessingTypeId { get; set; }
        public string Status { get; set; } = "pending";
        public int RetryCount { get; set; }
        public int MaxRetries { get; set; } = 3;
        public string? ErrorMessage { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? LastAttemptAt { get; set; }
        public DateTime? CompletedAt { get; set; }
    }

    public class AiQueueRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<AiQueueRepository> _logger;

        public AiQueueRepository(string connectionString, ILogger<AiQueueRepository> logger)
        {
            _connectionString = connectionString;
            _logger = logger;
        }

        public async Task<int> EnqueueAsync(AiQueueItem item)
        {
            const string sql = @"
                INSERT INTO AiProcessingQueue
                    (SessionId, FieldCode, OriginalValue, ProcessingTypeId, Status, RetryCount, MaxRetries, CreatedAt)
                OUTPUT INSERTED.Id
                VALUES
                    (@SessionId, @FieldCode, @OriginalValue, @ProcessingTypeId, 'pending', 0, @MaxRetries, GETDATE())";

            try
            {
                using var connection = new SqlConnection(_connectionString);
                return await connection.ExecuteScalarAsync<int>(sql, item);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to enqueue AI processing item for session {SessionId}, field {FieldCode}",
                    item.SessionId, item.FieldCode);
                return -1;
            }
        }

        public async Task<AiQueueItem?> DequeueNextAsync()
        {
            const string sql = @"
                UPDATE TOP (1) AiProcessingQueue
                SET Status = 'processing', LastAttemptAt = GETDATE(), RetryCount = RetryCount + 1
                OUTPUT INSERTED.*
                WHERE Status = 'pending' AND RetryCount < MaxRetries";

            using var connection = new SqlConnection(_connectionString);
            return await connection.QueryFirstOrDefaultAsync<AiQueueItem>(sql);
        }

        public async Task UpdateStatusAsync(int id, string status, string? errorMessage = null)
        {
            const string sql = @"
                UPDATE AiProcessingQueue
                SET Status = @Status,
                    ErrorMessage = @ErrorMessage,
                    CompletedAt = CASE WHEN @Status = 'completed' THEN GETDATE() ELSE NULL END
                WHERE Id = @Id";

            using var connection = new SqlConnection(_connectionString);
            await connection.ExecuteAsync(sql, new { Id = id, Status = status, ErrorMessage = errorMessage });
        }

        public async Task<IEnumerable<AiQueueItem>> GetPendingBySessionAsync(int sessionId)
        {
            const string sql = @"
                SELECT * FROM AiProcessingQueue
                WHERE SessionId = @SessionId AND Status IN ('pending', 'processing')
                ORDER BY CreatedAt";

            using var connection = new SqlConnection(_connectionString);
            return await connection.QueryAsync<AiQueueItem>(sql, new { SessionId = sessionId });
        }
    }
}
