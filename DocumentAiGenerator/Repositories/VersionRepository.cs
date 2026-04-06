using Dapper;
using Microsoft.Data.SqlClient;
using DocumentAiGenerator.Models;

namespace DocumentAiGenerator.Repositories
{
    public class VersionRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<VersionRepository> _logger;

        public VersionRepository(string connectionString, ILogger<VersionRepository> logger)
        {
            _connectionString = connectionString;
            _logger = logger;
        }

        public async Task<int> CreateVersionAsync(DocumentVersionDto version)
        {
            const string sql = @"
                INSERT INTO DocumentVersions
                    (SessionId, VersionNumber, GeneratedDocumentId, FieldSnapshot, ChangeSummary, CreatedAt, CreatedByUserId)
                OUTPUT INSERTED.Id
                VALUES
                    (@SessionId, @VersionNumber, @GeneratedDocumentId, @FieldSnapshot, @ChangeSummary, GETDATE(), @CreatedByUserId)";

            try
            {
                using var connection = new SqlConnection(_connectionString);
                return await connection.ExecuteScalarAsync<int>(sql, version);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating version {VersionNumber} for session {SessionId}",
                    version.VersionNumber, version.SessionId);
                throw;
            }
        }

        public async Task<IEnumerable<DocumentVersionDto>> GetVersionsBySessionAsync(int sessionId)
        {
            const string sql = @"
                SELECT * FROM DocumentVersions
                WHERE SessionId = @SessionId
                ORDER BY VersionNumber DESC";

            using var connection = new SqlConnection(_connectionString);
            return await connection.QueryAsync<DocumentVersionDto>(sql, new { SessionId = sessionId });
        }

        public async Task<DocumentVersionDto?> GetVersionAsync(int sessionId, int versionNumber)
        {
            const string sql = @"
                SELECT * FROM DocumentVersions
                WHERE SessionId = @SessionId AND VersionNumber = @VersionNumber";

            using var connection = new SqlConnection(_connectionString);
            return await connection.QueryFirstOrDefaultAsync<DocumentVersionDto>(sql,
                new { SessionId = sessionId, VersionNumber = versionNumber });
        }

        public async Task<string?> GetFieldSnapshotAsync(int sessionId, int versionNumber)
        {
            const string sql = @"
                SELECT FieldSnapshot FROM DocumentVersions
                WHERE SessionId = @SessionId AND VersionNumber = @VersionNumber";

            using var connection = new SqlConnection(_connectionString);
            return await connection.ExecuteScalarAsync<string?>(sql,
                new { SessionId = sessionId, VersionNumber = versionNumber });
        }
    }
}
