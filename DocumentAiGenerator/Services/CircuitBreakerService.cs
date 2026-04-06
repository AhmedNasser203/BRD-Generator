// ======================================================
// Enhanced Error Handling and Improvements
// ======================================================

namespace DocumentAiGenerator.Services
{
    /// <summary>
    /// Circuit breaker service for external API calls
    /// </summary>
    public class CircuitBreakerService
    {
        private readonly object _lock = new object();
        private DateTime _lastFailureTime = DateTime.MinValue;
        private int _failureCount = 0;
        private CircuitBreakerState _state = CircuitBreakerState.Closed;

        private readonly int _failureThreshold = 5;
        private readonly TimeSpan _timeout = TimeSpan.FromMinutes(1);
        private readonly ILogger<CircuitBreakerService> _logger;

        public CircuitBreakerService(ILogger<CircuitBreakerService> logger)
        {
            _logger = logger;
        }

        public async Task<T> ExecuteAsync<T>(Func<Task<T>> operation)
        {
            lock (_lock)
            {
                if (_state == CircuitBreakerState.Open)
                {
                    if (DateTime.UtcNow - _lastFailureTime < _timeout)
                    {
                        throw new InvalidOperationException("خدمة الذكاء الاصطناعي غير متاحة مؤقتاً. يرجى المحاولة لاحقاً.");
                    }

                    _state = CircuitBreakerState.HalfOpen;
                    _logger.LogInformation("Circuit breaker moved to HalfOpen state");
                }
            }

            try
            {
                var result = await operation();

                lock (_lock)
                {
                    if (_state == CircuitBreakerState.HalfOpen)
                    {
                        _state = CircuitBreakerState.Closed;
                        _failureCount = 0;
                        _logger.LogInformation("Circuit breaker moved to Closed state");
                    }
                }

                return result;
            }
            catch (Exception ex)
            {
                lock (_lock)
                {
                    _failureCount++;
                    _lastFailureTime = DateTime.UtcNow;

                    if (_failureCount >= _failureThreshold || _state == CircuitBreakerState.HalfOpen)
                    {
                        _state = CircuitBreakerState.Open;
                        _logger.LogWarning("Circuit breaker opened after {FailureCount} failures", _failureCount);
                    }
                }

                throw;
            }
        }
    }
}