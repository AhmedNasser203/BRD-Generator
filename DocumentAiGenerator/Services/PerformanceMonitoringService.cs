// ======================================================
// Enhanced Error Handling and Improvements
// ======================================================

namespace DocumentAiGenerator.Services
{
    /// <summary>
    /// Performance monitoring service
    /// </summary>
    public class PerformanceMonitoringService
    {
        private readonly ILogger<PerformanceMonitoringService> _logger;

        public PerformanceMonitoringService(ILogger<PerformanceMonitoringService> logger)
        {
            _logger = logger;
        }

        public async Task<T> MonitorAsync<T>(string operationName, Func<Task<T>> operation)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                var result = await operation();
                stopwatch.Stop();

                _logger.LogInformation("Operation {OperationName} completed successfully in {ElapsedMs}ms",
                    operationName, stopwatch.ElapsedMilliseconds);

                return result;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();

                _logger.LogError(ex, "Operation {OperationName} failed after {ElapsedMs}ms",
                    operationName, stopwatch.ElapsedMilliseconds);

                throw;
            }
        }
    }
}