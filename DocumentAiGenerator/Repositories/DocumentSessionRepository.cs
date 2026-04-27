// Repositories/SessionRepository.cs - Enhanced for Document Focus
using System.Data;
using Dapper;
using DocumentAiGenerator.Models;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace DocumentAiGenerator.Repositories
{
    public class SessionRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<SessionRepository> _logger;

        public SessionRepository(string connectionString, ILogger<SessionRepository> logger = null)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _logger = logger;
        }

        /// <summary>
        /// إنشاء جلسة وثيقة جديدة
        /// </summary>
        public async Task<Session> CreateSessionAsync(Session session)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    INSERT INTO Sessions (
                        SessionId, UserId, TemplateId, ProjectName, Status, 
                        SelectedSections, CollectedData, TotalSteps, CompletedSteps,
                        CurrentSectionId, CurrentFieldId, CreatedAt, LastUpdated
                    )
                    OUTPUT INSERTED.*
                    VALUES (
                        @SessionId, @UserId, @TemplateId, @ProjectName, @Status,
                        @SelectedSections, @CollectedData, @TotalSteps, @CompletedSteps,
                        @CurrentSectionId, @CurrentFieldId, @CreatedAt, @LastUpdated
                    )";

                var createdSession = await connection.QuerySingleAsync<Session>(sql, new
                {
                    SessionId = session.SessionId,
                    UserId = session.UserId,
                    TemplateId = session.TemplateId,
                    ProjectName = session.ProjectName,
                    Status = (int)session.Status,
                    SelectedSections = session.SelectedSections,
                    CollectedData = session.CollectedData,
                    TotalSteps = session.TotalSteps,
                    CompletedSteps = session.CompletedSteps,
                    CurrentSectionId = session.CurrentSectionId,
                    CurrentFieldId = session.CurrentFieldId,
                    CreatedAt = session.CreatedAt,
                    LastUpdated = session.LastUpdated
                });

                _logger?.LogInformation("Created document session {SessionId} for user {UserId}",
                    session.SessionId, session.UserId);

                return createdSession;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error creating document session {SessionId} for user {UserId}",
                    session.SessionId, session.UserId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على جلسة وثيقة
        /// </summary>
        public async Task<Session> GetSessionAsync(string sessionId, string userId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT 
                        ds.*,
                        dt.DisplayName as TemplateName,
                        dt.Description as TemplateDescription
                    FROM Sessions ds
                    LEFT JOIN Templates dt ON ds.TemplateId = dt.Id
                    WHERE ds.SessionId = @SessionId AND ds.UserId = @UserId";

                var session = await connection.QuerySingleOrDefaultAsync<Session>(sql, new
                {
                    SessionId = sessionId,
                    UserId = userId
                });

                if (session != null)
                {
                    // تحويل Status من int إلى enum
                    session.Status = (ProgressStatus)session.Status;
                }

                return session;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving document session {SessionId} for user {UserId}",
                    sessionId, userId);
                throw;
            }
        }

        public async Task<Session?> GetSessionBySessionIdAsync(string sessionId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                const string sql = @"
                    SELECT ds.*, dt.DisplayName as TemplateName, dt.Description as TemplateDescription
                    FROM Sessions ds
                    LEFT JOIN Templates dt ON ds.TemplateId = dt.Id
                    WHERE ds.SessionId = @SessionId";

                var session = await connection.QuerySingleOrDefaultAsync<Session>(sql, new { SessionId = sessionId });
                if (session != null)
                    session.Status = (ProgressStatus)session.Status;
                return session;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving session {SessionId}", sessionId);
                throw;
            }
        }

        /// <summary>
        /// تحديث جلسة وثيقة
        /// </summary>
        public async Task<bool> UpdateSessionAsync(Session session)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    UPDATE Sessions 
                    SET 
                        ProjectName = @ProjectName,
                        Status = @Status,
                        SelectedSections = @SelectedSections,
                        CollectedData = @CollectedData,
                        TotalSteps = @TotalSteps,
                        CompletedSteps = @CompletedSteps,
                        CurrentSectionId = @CurrentSectionId,
                        CurrentFieldId = @CurrentFieldId,
                        CurrentFieldType = @CurrentFieldType,
                        LastUpdated = @LastUpdated,
                        CompletedAt = @CompletedAt
                    WHERE SessionId = @SessionId AND UserId = @UserId";

                var rowsAffected = await connection.ExecuteAsync(sql, new
                {
                    ProjectName = session.ProjectName,
                    Status = (int)session.Status,
                    SelectedSections = session.SelectedSections,
                    CollectedData = session.CollectedData,
                    TotalSteps = session.TotalSteps,
                    CompletedSteps = session.CompletedSteps,
                    CurrentSectionId = session.CurrentSectionId,
                    CurrentFieldId = session.CurrentFieldId,
                    CurrentFieldType= session.CurrentFieldType,
                    LastUpdated = DateTime.UtcNow,
                    CompletedAt = session.CompletedAt,
                    SessionId = session.SessionId,
                    UserId = session.UserId
                });

                var success = rowsAffected > 0;

                if (success)
                {
                    _logger?.LogInformation("Updated document session {SessionId} for user {UserId}",
                        session.SessionId, session.UserId);
                }

                return success;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error updating document session {SessionId} for user {UserId}",
                    session.SessionId, session.UserId);
                throw;
            }
        }

        /// <summary>
        /// حذف جلسة وثيقة
        /// </summary>
        public async Task<bool> DeleteSessionAsync(string sessionId, string userId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                using var transaction = connection.BeginTransaction();

                try
                {
                    // حذف الوثائق المولدة المرتبطة بالجلسة
                    const string deleteDocumentsSql = @"
                        DELETE FROM GeneratedDocuments 
                        WHERE SessionId = (SELECT Id FROM Sessions WHERE SessionId = @SessionId AND UserId = @UserId)";

                    await connection.ExecuteAsync(deleteDocumentsSql, new { SessionId = sessionId, UserId = userId }, transaction);

                    // حذف الجلسة
                    const string deleteSessionSql = @"
                        DELETE FROM Sessions 
                        WHERE SessionId = @SessionId AND UserId = @UserId";

                    var rowsAffected = await connection.ExecuteAsync(deleteSessionSql, new { SessionId = sessionId, UserId = userId }, transaction);

                    transaction.Commit();

                    var success = rowsAffected > 0;

                    if (success)
                    {
                        _logger?.LogInformation("Deleted document session {SessionId} for user {UserId}",
                            sessionId, userId);
                    }

                    return success;
                }
                catch
                {
                    transaction.Rollback();
                    throw;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error deleting document session {SessionId} for user {UserId}",
                    sessionId, userId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على جلسات المستخدم
        /// </summary>
        public async Task<List<Session>> GetUserSessionsAsync(string userId, int limit = 100)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT TOP (@Limit)
                        ds.*,
                        dt.DisplayName as TemplateName,
                        dt.Description as TemplateDescription
                    FROM Sessions ds
                    LEFT JOIN Templates dt ON ds.TemplateId = dt.Id
                    WHERE ds.UserId = @UserId
                    ORDER BY ds.LastUpdated DESC";

                var sessions = await connection.QueryAsync<Session>(sql, new { UserId = userId, Limit = limit });

                // تحويل Status من int إلى enum لكل جلسة
                foreach (var session in sessions)
                {
                    session.Status = (ProgressStatus)session.Status;
                }

                _logger?.LogInformation("Retrieved {Count} document sessions for user {UserId}", sessions.Count(), userId);

                return sessions.ToList();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving document sessions for user {UserId}", userId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على جلسات المستخدم حسب نوع الوثيقة
        /// </summary>
        public async Task<List<Session>> GetUserSessionsByTemplateAsync(string userId, int templateId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT 
                        ds.*,
                        dt.DisplayName as TemplateName,
                        dt.Description as TemplateDescription
                    FROM Sessions ds
                    LEFT JOIN Templates dt ON ds.TemplateId = dt.Id
                    WHERE ds.UserId = @UserId AND ds.TemplateId = @TemplateId
                    ORDER BY ds.LastUpdated DESC";

                var sessions = await connection.QueryAsync<Session>(sql, new
                {
                    UserId = userId,
                    TemplateId = templateId
                });

                foreach (var session in sessions)
                {
                    session.Status = (ProgressStatus)session.Status;
                }

                return sessions.ToList();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving document sessions for user {UserId} and document type {TemplateId}",
                    userId, templateId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على الجلسات النشطة للمستخدم
        /// </summary>
        public async Task<List<Session>> GetActiveSessionsAsync(string userId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT 
                        ds.*,
                        dt.DisplayName as TemplateName,
                        dt.Description as TemplateDescription
                    FROM Sessions ds
                    LEFT JOIN Templates dt ON ds.TemplateId = dt.Id
                    WHERE ds.UserId = @UserId 
                    AND ds.Status IN (@Started, @InProgress)
                    ORDER BY ds.LastUpdated DESC";

                var sessions = await connection.QueryAsync<Session>(sql, new
                {
                    UserId = userId,
                    Started = (int)ProgressStatus.Started,
                    InProgress = (int)ProgressStatus.InProgress
                });

                foreach (var session in sessions)
                {
                    session.Status = (ProgressStatus)session.Status;
                }

                return sessions.ToList();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving active sessions for user {UserId}", userId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على الجلسات المكتملة للمستخدم
        /// </summary>
        public async Task<List<Session>> GetCompletedSessionsAsync(string userId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT 
                        ds.*,
                        dt.DisplayName as TemplateName,
                        dt.Description as TemplateDescription
                    FROM Sessions ds
                    LEFT JOIN Templates dt ON ds.TemplateId = dt.Id
                    WHERE ds.UserId = @UserId 
                    AND ds.Status = @Completed
                    ORDER BY ds.CompletedAt DESC";

                var sessions = await connection.QueryAsync<Session>(sql, new
                {
                    UserId = userId,
                    Completed = (int)ProgressStatus.Completed
                });

                foreach (var session in sessions)
                {
                    session.Status = (ProgressStatus)session.Status;
                }

                return sessions.ToList();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving completed sessions for user {UserId}", userId);
                throw;
            }
        }

        /// <summary>
        /// البحث في جلسات المستخدم
        /// </summary>
        public async Task<List<Session>> SearchUserSessionsAsync(string userId, string searchTerm)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT 
                        ds.*,
                        dt.DisplayName as TemplateName,
                        dt.Description as TemplateDescription
                    FROM Sessions ds
                    LEFT JOIN Templates dt ON ds.TemplateId = dt.Id
                    WHERE ds.UserId = @UserId 
                    AND (ds.ProjectName LIKE @SearchTerm OR dt.DisplayName LIKE @SearchTerm)
                    ORDER BY ds.LastUpdated DESC";

                var sessions = await connection.QueryAsync<Session>(sql, new
                {
                    UserId = userId,
                    SearchTerm = $"%{searchTerm}%"
                });

                foreach (var session in sessions)
                {
                    session.Status = (ProgressStatus)session.Status;
                }

                return sessions.ToList();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error searching sessions for user {UserId} with term {SearchTerm}",
                    userId, searchTerm);
                throw;
            }
        }

        /// <summary>
        /// الحصول على إحصائيات جلسات المستخدم
        /// </summary>
        public async Task<SessionStats> GetSessionStatsAsync(string userId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT 
                        COUNT(*) as TotalSessions,
                        COUNT(CASE WHEN Status = @Started THEN 1 END) as StartedSessions,
                        COUNT(CASE WHEN Status = @InProgress THEN 1 END) as InProgressSessions,
                        COUNT(CASE WHEN Status = @Completed THEN 1 END) as CompletedSessions,
                        AVG(CASE WHEN Status = @Completed THEN CompletedSteps * 1.0 / NULLIF(TotalSteps, 0) END) * 100 as AverageCompletionRate,
                        MAX(LastUpdated) as LastActivity
                    FROM Sessions 
                    WHERE UserId = @UserId";

                var stats = await connection.QuerySingleAsync<SessionStats>(sql, new
                {
                    UserId = userId,
                    Started = (int)ProgressStatus.Started,
                    InProgress = (int)ProgressStatus.InProgress,
                    Completed = (int)ProgressStatus.Completed
                });

                return stats;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error getting session stats for user {UserId}", userId);
                throw;
            }
        }

        /// <summary>
        /// تنظيف الجلسات القديمة غير المكتملة
        /// </summary>
        public async Task<int> CleanupOldSessionsAsync(TimeSpan maxAge)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                var cutoffDate = DateTime.UtcNow.Subtract(maxAge);

                const string sql = @"
                    DELETE FROM Sessions 
                    WHERE Status IN (@Started, @InProgress)
                    AND LastUpdated < @CutoffDate";

                var deletedCount = await connection.ExecuteAsync(sql, new
                {
                    Started = (int)ProgressStatus.Started,
                    InProgress = (int)ProgressStatus.InProgress,
                    CutoffDate = cutoffDate
                });

                _logger?.LogInformation("Cleaned up {Count} old document sessions older than {MaxAge}",
                    deletedCount, maxAge);

                return deletedCount;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error cleaning up old sessions");
                throw;
            }
        }

        /// <summary>
        /// تحديث آخر نشاط للجلسة
        /// </summary>
        public async Task<bool> UpdateLastActivityAsync(string sessionId, string userId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    UPDATE Sessions 
                    SET LastUpdated = @LastUpdated
                    WHERE SessionId = @SessionId AND UserId = @UserId";

                var rowsAffected = await connection.ExecuteAsync(sql, new
                {
                    LastUpdated = DateTime.UtcNow,
                    SessionId = sessionId,
                    UserId = userId
                });

                return rowsAffected > 0;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error updating last activity for session {SessionId}", sessionId);
                throw;
            }
        }

        // ── Wizard State (002) ────────────────────────────────────────────────────

        /// <summary>
        /// Get the WizardState JSON string for a session.
        /// Returns null for legacy sessions that predate the wizard feature.
        /// </summary>
        public async Task<string?> GetWizardStateAsync(string sessionId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var sql = "SELECT WizardState FROM Sessions WHERE SessionId = @SessionId";
                return await connection.QueryFirstOrDefaultAsync<string>(sql, new { SessionId = sessionId });
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving wizard state for session {SessionId}", sessionId);
                throw;
            }
        }

        /// <summary>
        /// Fetch current DisplayName for each sectionId from the Sections table.
        /// Used by WizardStateService to freshen stale display names stored in WizardState JSON.
        /// </summary>
        public async Task<Dictionary<int, string>> GetSectionDisplayNamesByIdsAsync(IEnumerable<int> sectionIds)
        {
            var idList = sectionIds?.ToList() ?? new List<int>();
            if (idList.Count == 0) return new Dictionary<int, string>();
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var rows = await connection.QueryAsync<(int Id, string DisplayName)>(
                    "SELECT Id, DisplayName FROM Sections WHERE Id IN @Ids",
                    new { Ids = idList });
                return rows.ToDictionary(r => r.Id, r => r.DisplayName);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error fetching section display names");
                return new Dictionary<int, string>();
            }
        }

        /// <summary>
        /// Persist updated WizardState JSON back to the Sessions row.
        /// </summary>
        public async Task<bool> UpdateWizardStateAsync(string sessionId, string wizardStateJson)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var sql = @"
                    UPDATE Sessions
                    SET WizardState = @WizardState, LastUpdated = @LastUpdated
                    WHERE SessionId = @SessionId";
                var rows = await connection.ExecuteAsync(sql, new
                {
                    SessionId = sessionId,
                    WizardState = wizardStateJson,
                    LastUpdated = DateTime.UtcNow
                });
                return rows > 0;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error updating wizard state for session {SessionId}", sessionId);
                throw;
            }
        }
    }

    /// <summary>
    /// إحصائيات جلسات الوثائق
    /// </summary>
    public class SessionStats
    {
        public int TotalSessions { get; set; }
        public int StartedSessions { get; set; }
        public int InProgressSessions { get; set; }
        public int CompletedSessions { get; set; }
        public decimal? AverageCompletionRate { get; set; }
        public DateTime? LastActivity { get; set; }
    }
}