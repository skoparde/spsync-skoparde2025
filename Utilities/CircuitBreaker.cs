using Microsoft.Extensions.Logging;
using System;
using System.Threading.Tasks;

namespace SPSyncFunction.Utilities
{
    /// <summary>
    /// Implements circuit breaker pattern to handle throttling and prevent cascading failures
    /// </summary>
    public class CircuitBreaker
    {
        private readonly ILogger _logger;
        private readonly int _failureThreshold;
        private readonly int _successThreshold;
        private readonly int _timeoutSeconds;
        private int _failureCount;
        private int _successCount;
        private DateTime? _lastFailureTime;

        public CircuitBreakerState State { get; private set; }

        public CircuitBreaker(ILogger logger, int failureThreshold = 5, int successThreshold = 2, int timeoutSeconds = 60)
        {
            _logger = logger;
            _failureThreshold = failureThreshold;
            _successThreshold = successThreshold;
            _timeoutSeconds = timeoutSeconds;
            State = CircuitBreakerState.Closed;
        }

        public async Task<T> ExecuteAsync<T>(Func<Task<T>> operation, string operationName)
        {
            if (State == CircuitBreakerState.Open)
            {
                if (DateTime.UtcNow.Subtract(_lastFailureTime.Value).TotalSeconds > _timeoutSeconds)
                {
                    _logger.LogInformation($"Circuit breaker transitioning to Half-Open for {operationName}");
                    State = CircuitBreakerState.HalfOpen;
                    _successCount = 0;
                }
                else
                {
                    throw new CircuitBreakerOpenException(
                        $"Circuit breaker is OPEN for {operationName}. Service is temporarily unavailable.");
                }
            }

            try
            {
                var result = await operation();

                if (State == CircuitBreakerState.HalfOpen)
                {
                    _successCount++;
                    if (_successCount >= _successThreshold)
                    {
                        State = CircuitBreakerState.Closed;
                        _failureCount = 0;
                        _logger.LogInformation($"Circuit breaker is now CLOSED for {operationName}");
                    }
                }
                else if (State == CircuitBreakerState.Closed)
                {
                    _failureCount = 0;
                }

                return result;
            }
            catch (Exception ex)
            {
                _failureCount++;
                _lastFailureTime = DateTime.UtcNow;

                if (State == CircuitBreakerState.HalfOpen)
                {
                    State = CircuitBreakerState.Open;
                    _logger.LogError($"Circuit breaker is now OPEN for {operationName}. Failed during half-open state.");
                    throw;
                }

                if (_failureCount >= _failureThreshold)
                {
                    State = CircuitBreakerState.Open;
                    _logger.LogError(
                        $"Circuit breaker is now OPEN for {operationName}. Failure threshold ({_failureThreshold}) exceeded.");
                }

                throw;
            }
        }

        public async Task ExecuteAsync(Func<Task> operation, string operationName)
        {
            if (State == CircuitBreakerState.Open)
            {
                if (DateTime.UtcNow.Subtract(_lastFailureTime.Value).TotalSeconds > _timeoutSeconds)
                {
                    _logger.LogInformation($"Circuit breaker transitioning to Half-Open for {operationName}");
                    State = CircuitBreakerState.HalfOpen;
                    _successCount = 0;
                }
                else
                {
                    throw new CircuitBreakerOpenException(
                        $"Circuit breaker is OPEN for {operationName}. Service is temporarily unavailable.");
                }
            }

            try
            {
                await operation();

                if (State == CircuitBreakerState.HalfOpen)
                {
                    _successCount++;
                    if (_successCount >= _successThreshold)
                    {
                        State = CircuitBreakerState.Closed;
                        _failureCount = 0;
                        _logger.LogInformation($"Circuit breaker is now CLOSED for {operationName}");
                    }
                }
                else if (State == CircuitBreakerState.Closed)
                {
                    _failureCount = 0;
                }
            }
            catch (Exception ex)
            {
                _failureCount++;
                _lastFailureTime = DateTime.UtcNow;

                if (State == CircuitBreakerState.HalfOpen)
                {
                    State = CircuitBreakerState.Open;
                    _logger.LogError($"Circuit breaker is now OPEN for {operationName}. Failed during half-open state.");
                    throw;
                }

                if (_failureCount >= _failureThreshold)
                {
                    State = CircuitBreakerState.Open;
                    _logger.LogError(
                        $"Circuit breaker is now OPEN for {operationName}. Failure threshold ({_failureThreshold}) exceeded.");
                }

                throw;
            }
        }

        public void Reset()
        {
            State = CircuitBreakerState.Closed;
            _failureCount = 0;
            _successCount = 0;
            _lastFailureTime = null;
        }
    }

    public enum CircuitBreakerState
    {
        Closed,
        Open,
        HalfOpen
    }

    public class CircuitBreakerOpenException : Exception
    {
        public CircuitBreakerOpenException(string message) : base(message) { }
    }
}
