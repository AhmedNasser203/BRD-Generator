// Repositories/UserRepository.cs
using Dapper;
using System.Data;
using DocumentAiGenerator.Models;
using Microsoft.Data.SqlClient;

namespace DocumentAiGenerator.Repositories
{
    public class UserRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<UserRepository> _logger;

        public UserRepository(string connectionString, ILogger<UserRepository> logger)
        {
            _connectionString = connectionString;
            _logger = logger;
        }

        private IDbConnection CreateConnection()
        {
            return new SqlConnection(_connectionString);
        }

        public async Task<User?> GetUserByEmailAsync(string email)
        {
            const string sql = @"
                SELECT Id, Email, Password, ArabicName, EnglishName, NickName, EmployeeNumber, CreatedAt, LastLoginAt, IsActive, MustResetPassword
                FROM Users 
                WHERE Email = @Email AND IsActive = 1";

            using var connection = CreateConnection();
            return await connection.QueryFirstOrDefaultAsync<User>(sql, new { Email = email });
        }

        public async Task<User?> GetUserByIdAsync(string id)
        {
            const string sql = @"
                SELECT Id, Email, Password, ArabicName, EnglishName, NickName, EmployeeNumber, CreatedAt, LastLoginAt, IsActive, MustResetPassword
                FROM Users 
                WHERE Id = @Id AND IsActive = 1";

            using var connection = CreateConnection();
            return await connection.QueryFirstOrDefaultAsync<User>(sql, new { Id = id });
        }

        public async Task<User> CreateUserAsync(string email, string password, string arabicName, string englishName)
        {
            var userId = Guid.NewGuid().ToString();
            var now = DateTime.UtcNow;

            const string sql = @"
                INSERT INTO Users (Id, Email, Password, ArabicName, EnglishName, CreatedAt, IsActive)
                VALUES (@Id, @Email, @Password, @ArabicName, @EnglishName, @CreatedAt, @IsActive)";

            using var connection = CreateConnection();
            await connection.ExecuteAsync(sql, new
            {
                Id = userId,
                Email = email,
                Password = password,
                ArabicName = arabicName,
                EnglishName = englishName,
                CreatedAt = now,
                IsActive = true
            });

            return new User
            {
                Id = userId,
                Email = email,
                Password = password,
                ArabicName = arabicName,
                EnglishName = englishName,
                CreatedAt = now,
                IsActive = true
            };
        }

        public async Task UpdateLastLoginAsync(string userId)
        {
            const string sql = @"
                UPDATE Users 
                SET LastLoginAt = @LastLoginAt 
                WHERE Id = @Id";

            using var connection = CreateConnection();
            await connection.ExecuteAsync(sql, new { Id = userId, LastLoginAt = DateTime.UtcNow });
        }

        public async Task UpdatePasswordAsync(string userId, string newPassword)
        {
            const string sql = @"
                UPDATE Users 
                SET Password = @Password ,
                 MustResetPassword = 0 
                WHERE Id = @Id";

            using var connection = CreateConnection();
            await connection.ExecuteAsync(sql, new { Id = userId, Password = newPassword });
        }

        public async Task UpdateMustResetPasswordAsync(string userId, bool mustResetPassword)
        {
            const string sql = @"
                UPDATE Users 
                SET MustResetPassword = @MustResetPassword 
                WHERE Id = @Id";

            using var connection = CreateConnection();
            await connection.ExecuteAsync(sql, new { Id = userId, MustResetPassword = mustResetPassword });
        }

        public async Task<bool> EmailExistsAsync(string email)
        {
            const string sql = @"
                SELECT COUNT(*) FROM Users 
                WHERE Email = @Email";

            using var connection = CreateConnection();
            var count = await connection.QueryFirstAsync<int>(sql, new { Email = email });
            return count > 0;
        }

        public async Task<string> GetUserPasswordAsync(string userId)
        {
            const string sql = @"
                SELECT Password FROM Users 
                WHERE Id = @Id AND IsActive = 1";

            using var connection = CreateConnection();
            return await connection.QueryFirstOrDefaultAsync<string>(sql, new { Id = userId }) ?? string.Empty;
        }

        public async Task<BaseEmployeeData?> GetBaseEmployeeDateBySessionIdAsync(string sessionId)
        {
            try
            {
                using var connection = CreateConnection();
                var emp = await connection.QueryFirstOrDefaultAsync<BaseEmployeeData>(
                    "[dbo].[GetBaseEmployeeDataBySessionId]",
                    new { SessionId = sessionId },
                    commandType: CommandType.StoredProcedure);
                return emp;
            }
            catch (Exception ex)
            {
                // Better exception handling - preserves the original stack trace
                throw;
            }
        }
    }
}