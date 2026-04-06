// ======================================================
// Enhanced Error Handling and Improvements
// ======================================================

using Microsoft.Extensions.Caching.Memory;

namespace DocumentAiGenerator.Services
{
    /// <summary>
    /// Metrics service for monitoring
    /// </summary>
    public class MetricsService
    {
        private readonly ILogger<MetricsService> _logger;
        private readonly IMemoryCache _cache;

        public MetricsService(ILogger<MetricsService> logger, IMemoryCache cache)
        {
            _logger = logger;
            _cache = cache;
        }

        public async Task RecordN8nCallAsync(string operation, TimeSpan duration, bool success)
        {
            var metricKey = $"n8n_metrics_{operation}_{DateTime.UtcNow:yyyy-MM-dd-HH}";

            var metrics = _cache.GetOrCreate(metricKey, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(2);
                return new N8nMetrics { Operation = operation };
            });

            metrics.TotalCalls++;
            metrics.TotalDuration += duration;

            if (success)
                metrics.SuccessfulCalls++;
            else
                metrics.FailedCalls++;

            if (duration > metrics.MaxDuration)
                metrics.MaxDuration = duration;

            if (metrics.MinDuration == TimeSpan.Zero || duration < metrics.MinDuration)
                metrics.MinDuration = duration;

            _logger.LogInformation("N8N {Operation} call completed in {DurationMs}ms, Success: {Success}",
                operation, duration.TotalMilliseconds, success);
        }

        public async Task<List<N8nMetrics>> GetMetricsAsync(DateTime? from = null, DateTime? to = null)
        {
            // Implementation to retrieve metrics from cache or database
            return new List<N8nMetrics>();
        }
    }
}