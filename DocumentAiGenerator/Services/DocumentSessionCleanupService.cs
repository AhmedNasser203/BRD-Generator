// Models/DocumentModels.cs - Updated Document Models

// Models/DocumentModels.cs - Updated Document Models

// Models/DocumentModels.cs - Updated Document Models

// Models/DocumentModels.cs - Updated Document Models

// Models/DocumentModels.cs - Updated Document Models

// Models/DocumentModels.cs - Updated Document Models

// Models/DocumentModels.cs - Updated Document Models

// Models/DocumentModels.cs - Updated Document Models
using DocumentAiGenerator.Repositories;

namespace DocumentAiGenerator.Services
{
    // Background Service for Cleanup
    public class SessionCleanupService : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<SessionCleanupService> _logger;
        private readonly TimeSpan _cleanupInterval = TimeSpan.FromHours(6);

        public SessionCleanupService(IServiceProvider serviceProvider, ILogger<SessionCleanupService> logger)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _serviceProvider.CreateScope();
                    var sessionRepository = scope.ServiceProvider.GetRequiredService<SessionRepository>();

                    var cleanedCount = await sessionRepository.CleanupOldSessionsAsync(TimeSpan.FromDays(7));

                    if (cleanedCount > 0)
                    {
                        _logger.LogInformation("Cleaned up {Count} old document sessions", cleanedCount);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error during document session cleanup");
                }

                await Task.Delay(_cleanupInterval, stoppingToken);
            }
        }
    }
}