// Repositories/BookmarkRepository.cs - Updated for Documents
using System.Data;
using Microsoft.Data.SqlClient;
using Dapper;
using DocumentAiGenerator.Models;

namespace DocumentAiGenerator.Repositories
{
    public class BookmarkRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<BookmarkRepository> _logger;

        public BookmarkRepository(string connectionString, ILogger<BookmarkRepository> logger = null)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _logger = logger;
        }

        /// <summary>
        /// الحصول على جميع العلامات المرجعية للمستخدم
        /// </summary>
        public async Task<List<Bookmark>> GetUserBookmarksAsync(string userId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT 
                        b.Id,
                        b.UserId,
                        b.SessionId,
                        b.Title,
                        b.Description,
                        b.CreatedAt,
                        CASE 
                            WHEN ds.SessionId IS NOT NULL THEN 'Document'
                            ELSE 'Chat'
                        END as BookmarkType
                    FROM Bookmarks b
                    LEFT JOIN Sessions ds ON b.SessionId = ds.SessionId
                    WHERE b.UserId = @UserId
                    ORDER BY b.CreatedAt DESC";

                var bookmarks = await connection.QueryAsync<Bookmark>(sql, new { UserId = userId });

                _logger?.LogInformation("Retrieved {Count} bookmarks for user {UserId}", bookmarks.Count(), userId);

                return bookmarks.ToList();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving bookmarks for user {UserId}", userId);
                throw;
            }
        }

        /// <summary>
        /// إنشاء علامة مرجعية جديدة للوثائق
        /// </summary>
        public async Task<Bookmark> CreateDocumentBookmarkAsync(string userId, string sessionId, string title, string description)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    INSERT INTO Bookmarks (UserId, SessionId, Title, Description, CreatedAt)
                    OUTPUT INSERTED.*
                    VALUES (@UserId, @SessionId, @Title, @Description, @CreatedAt)";

                var bookmark = await connection.QuerySingleAsync<Bookmark>(sql, new
                {
                    UserId = userId,
                    SessionId = sessionId,
                    Title = title,
                    Description = description,
                    CreatedAt = DateTime.UtcNow
                });

                _logger?.LogInformation("Created bookmark {BookmarkId} for user {UserId} and session {SessionId}",
                    bookmark.Id, userId, sessionId);

                return bookmark;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error creating bookmark for user {UserId} and session {SessionId}", userId, sessionId);
                throw;
            }
        }

        /// <summary>
        /// حذف علامة مرجعية
        /// </summary>
        public async Task<bool> DeleteBookmarkAsync(int bookmarkId, string userId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    DELETE FROM Bookmarks 
                    WHERE Id = @BookmarkId AND UserId = @UserId";

                var rowsAffected = await connection.ExecuteAsync(sql, new
                {
                    BookmarkId = bookmarkId,
                    UserId = userId
                });

                var success = rowsAffected > 0;

                if (success)
                {
                    _logger?.LogInformation("Deleted bookmark {BookmarkId} for user {UserId}", bookmarkId, userId);
                }
                else
                {
                    _logger?.LogWarning("Attempted to delete bookmark {BookmarkId} for user {UserId} but no rows were affected",
                        bookmarkId, userId);
                }

                return success;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error deleting bookmark {BookmarkId} for user {UserId}", bookmarkId, userId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على علامة مرجعية بالمعرف
        /// </summary>
        public async Task<Bookmark> GetBookmarkByIdAsync(int bookmarkId, string userId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT * FROM Bookmarks 
                    WHERE Id = @BookmarkId AND UserId = @UserId";

                var bookmark = await connection.QuerySingleOrDefaultAsync<Bookmark>(sql, new
                {
                    BookmarkId = bookmarkId,
                    UserId = userId
                });

                return bookmark;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error retrieving bookmark {BookmarkId} for user {UserId}", bookmarkId, userId);
                throw;
            }
        }

        /// <summary>
        /// تحديث علامة مرجعية
        /// </summary>
        public async Task<bool> UpdateBookmarkAsync(int bookmarkId, string userId, string title, string description)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    UPDATE Bookmarks 
                    SET Title = @Title, Description = @Description
                    WHERE Id = @BookmarkId AND UserId = @UserId";

                var rowsAffected = await connection.ExecuteAsync(sql, new
                {
                    BookmarkId = bookmarkId,
                    UserId = userId,
                    Title = title,
                    Description = description
                });

                var success = rowsAffected > 0;

                if (success)
                {
                    _logger?.LogInformation("Updated bookmark {BookmarkId} for user {UserId}", bookmarkId, userId);
                }

                return success;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error updating bookmark {BookmarkId} for user {UserId}", bookmarkId, userId);
                throw;
            }
        }

        /// <summary>
        /// البحث في العلامات المرجعية
        /// </summary>
        public async Task<List<Bookmark>> SearchBookmarksAsync(string userId, string searchTerm)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT 
                        b.Id,
                        b.UserId,
                        b.SessionId,
                        b.Title,
                        b.Description,
                        b.CreatedAt,
                        CASE 
                            WHEN ds.SessionId IS NOT NULL THEN 'Document'
                            ELSE 'Chat'
                        END as BookmarkType
                    FROM Bookmarks b
                    LEFT JOIN Sessions ds ON b.SessionId = ds.SessionId
                    WHERE b.UserId = @UserId 
                    AND (b.Title LIKE @SearchTerm OR b.Description LIKE @SearchTerm)
                    ORDER BY b.CreatedAt DESC";

                var bookmarks = await connection.QueryAsync<Bookmark>(sql, new
                {
                    UserId = userId,
                    SearchTerm = $"%{searchTerm}%"
                });

                return bookmarks.ToList();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error searching bookmarks for user {UserId} with term {SearchTerm}", userId, searchTerm);
                throw;
            }
        }

        /// <summary>
        /// الحصول على إحصائيات العلامات المرجعية للمستخدم
        /// </summary>
        public async Task<BookmarkStats> GetBookmarkStatsAsync(string userId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT 
                        COUNT(*) as TotalBookmarks,
                        COUNT(CASE WHEN ds.SessionId IS NOT NULL THEN 1 END) as DocumentBookmarks,
                        COUNT(CASE WHEN ds.SessionId IS NULL THEN 1 END) as ChatBookmarks
                    FROM Bookmarks b
                    LEFT JOIN Sessions ds ON b.SessionId = ds.SessionId
                    WHERE b.UserId = @UserId";

                var stats = await connection.QuerySingleAsync<BookmarkStats>(sql, new { UserId = userId });

                return stats;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error getting bookmark stats for user {UserId}", userId);
                throw;
            }
        }

        /// <summary>
        /// حذف جميع العلامات المرجعية للمستخدم
        /// </summary>
        public async Task<int> ClearAllBookmarksAsync(string userId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    DELETE FROM Bookmarks 
                    WHERE UserId = @UserId";

                var deletedCount = await connection.ExecuteAsync(sql, new { UserId = userId });

                _logger?.LogInformation("Cleared {Count} bookmarks for user {UserId}", deletedCount, userId);

                return deletedCount;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error clearing bookmarks for user {UserId}", userId);
                throw;
            }
        }

        /// <summary>
        /// التحقق من وجود علامة مرجعية للجلسة
        /// </summary>
        public async Task<bool> HasBookmarkForSessionAsync(string userId, string sessionId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                    SELECT COUNT(1) FROM Bookmarks 
                    WHERE UserId = @UserId AND SessionId = @SessionId";

                var count = await connection.QuerySingleAsync<int>(sql, new
                {
                    UserId = userId,
                    SessionId = sessionId
                });

                return count > 0;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error checking bookmark existence for user {UserId} and session {SessionId}", userId, sessionId);
                throw;
            }
        }
    }

    /// <summary>
    /// إحصائيات العلامات المرجعية
    /// </summary>
    public class BookmarkStats
    {
        public int TotalBookmarks { get; set; }
        public int DocumentBookmarks { get; set; }
        public int ChatBookmarks { get; set; }
    }
}