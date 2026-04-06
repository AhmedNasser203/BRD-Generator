using Dapper;
using Microsoft.Data.SqlClient;
using DocumentAiGenerator.Models;
using System.Text.Json;

namespace DocumentAiGenerator.Repositories
{
    public class QualityRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<QualityRepository> _logger;

        public QualityRepository(string connectionString, ILogger<QualityRepository> logger)
        {
            _connectionString = connectionString;
            _logger = logger;
        }

        public async Task<int> SaveQualityScoreAsync(QualityScoreDto score)
        {
            const string sql = @"
                MERGE QualityScores AS target
                USING (SELECT @SessionId, @VersionNumber) AS source (SessionId, VersionNumber)
                ON (target.SessionId = source.SessionId AND target.VersionNumber = source.VersionNumber)
                WHEN MATCHED THEN
                    UPDATE SET
                        OverallScore      = @OverallScore,
                        CompletenessScore = @CompletenessScore,
                        ConsistencyScore  = @ConsistencyScore,
                        ClarityScore      = @ClarityScore,
                        BestPracticeScore = @BestPracticeScore,
                        Contradictions    = @Contradictions,
                        Gaps              = @Gaps,
                        Recommendations   = @Recommendations,
                        ReviewedAt        = GETDATE()
                WHEN NOT MATCHED THEN
                    INSERT (SessionId, VersionNumber, OverallScore, CompletenessScore, ConsistencyScore,
                            ClarityScore, BestPracticeScore, Contradictions, Gaps, Recommendations, ReviewedAt)
                    VALUES (@SessionId, @VersionNumber, @OverallScore, @CompletenessScore, @ConsistencyScore,
                            @ClarityScore, @BestPracticeScore, @Contradictions, @Gaps, @Recommendations, GETDATE())
                OUTPUT INSERTED.Id;";

            try
            {
                using var connection = new SqlConnection(_connectionString);
                return await connection.ExecuteScalarAsync<int>(sql, new
                {
                    SessionId = int.TryParse(score.SessionId, out var sid) ? sid : 0,
                    score.VersionNumber,
                    score.OverallScore,
                    score.CompletenessScore,
                    score.ConsistencyScore,
                    score.ClarityScore,
                    score.BestPracticeScore,
                    Contradictions = JsonSerializer.Serialize(score.Contradictions),
                    Gaps = JsonSerializer.Serialize(score.Gaps),
                    Recommendations = JsonSerializer.Serialize(score.Recommendations)
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving quality score for session {SessionId}", score.SessionId);
                throw;
            }
        }

        public async Task<QualityScoreDto?> GetLatestScoreAsync(string sessionId)
        {
            const string sql = @"
                SELECT TOP 1 * FROM QualityScores
                WHERE SessionId = @SessionId
                ORDER BY ReviewedAt DESC";

            try
            {
                using var connection = new SqlConnection(_connectionString);
                var row = await connection.QueryFirstOrDefaultAsync<dynamic>(sql,
                    new { SessionId = int.TryParse(sessionId, out var sid) ? sid : 0 });

                return row == null ? null : MapRow(row, sessionId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving latest quality score for session {SessionId}", sessionId);
                return null;
            }
        }

        public async Task<QualityScoreDto?> GetScoreByVersionAsync(string sessionId, int versionNumber)
        {
            const string sql = @"
                SELECT * FROM QualityScores
                WHERE SessionId = @SessionId AND VersionNumber = @VersionNumber";

            try
            {
                using var connection = new SqlConnection(_connectionString);
                var row = await connection.QueryFirstOrDefaultAsync<dynamic>(sql,
                    new
                    {
                        SessionId = int.TryParse(sessionId, out var sid) ? sid : 0,
                        VersionNumber = versionNumber
                    });

                return row == null ? null : MapRow(row, sessionId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving quality score for session {SessionId} version {Version}", sessionId, versionNumber);
                return null;
            }
        }

        private static QualityScoreDto MapRow(dynamic row, string sessionId)
        {
            return new QualityScoreDto
            {
                Id = row.Id,
                SessionId = sessionId,
                VersionNumber = row.VersionNumber,
                OverallScore = row.OverallScore,
                CompletenessScore = row.CompletenessScore,
                ConsistencyScore = row.ConsistencyScore,
                ClarityScore = row.ClarityScore,
                BestPracticeScore = row.BestPracticeScore,
                ReviewedAt = row.ReviewedAt,
                Contradictions = ParseJson<List<ContradictionDto>>(row.Contradictions),
                Gaps = ParseJson<List<GapDto>>(row.Gaps),
                Recommendations = ParseJson<List<RecommendationDto>>(row.Recommendations)
            };
        }

        private static T ParseJson<T>(string? json) where T : new()
        {
            if (string.IsNullOrEmpty(json)) return new T();
            try { return JsonSerializer.Deserialize<T>(json) ?? new T(); }
            catch { return new T(); }
        }
    }
}
