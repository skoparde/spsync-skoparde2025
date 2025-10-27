using Microsoft.Extensions.Logging;
using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace SPSyncFunction.Utilities
{
    /// <summary>
    /// Implements exponential backoff retry policy for handling transient failures
    /// </summary>
    public class RetryPolicy
    {
        private readonly ILogger _logger;
        private readonly int _maxRetries;
        private readonly int _initialDelayMs;
        private readonly int _maxDelayMs;
        private readonly double _backoffMultiplier;

        public RetryPolicy(ILogger logger, int maxRetries = 5, int initialDelayMs = 1000, int maxDelayMs = 60000, double backoffMultiplier = 2.0)
        {
            _logger = logger;
            _maxRetries = maxRetries;
            _initialDelayMs = initialDelayMs;
            _maxDelayMs = maxDelayMs;
            _backoffMultiplier = backoffMultiplier;
        }

        public async Task<T> ExecuteAsync<T>(Func<Task<T>> operation, string operationName)
        {
            int retryCount = 0;

            while (true)
            {
                try
                {
                    return await operation();
                }
                catch (Exception ex) when (IsTransientError(ex) && retryCount < _maxRetries)
                {
                    retryCount++;
                    var delayMs = CalculateDelay(retryCount);

                    _logger.LogWarning(
                        $"Transient error in {operationName} (attempt {retryCount}/{_maxRetries}): {ex.Message}. " +
                        $"Retrying in {delayMs}ms...");

                    await Task.Delay(delayMs);
                }
                catch (Exception ex) when (IsThrottlingError(ex) && retryCount < _maxRetries)
                {
                    retryCount++;
                    var delayMs = CalculateDelay(retryCount) * 2; // Double delay for throttling

                    _logger.LogWarning(
                        $"Throttling error in {operationName} (attempt {retryCount}/{_maxRetries}): {ex.Message}. " +
                        $"Backing off for {delayMs}ms...");

                    await Task.Delay(delayMs);
                }
            }
        }

        public async Task ExecuteAsync(Func<Task> operation, string operationName)
        {
            int retryCount = 0;

            while (true)
            {
                try
                {
                    await operation();
                    return;
                }
                catch (Exception ex) when (IsTransientError(ex) && retryCount < _maxRetries)
                {
                    retryCount++;
                    var delayMs = CalculateDelay(retryCount);

                    _logger.LogWarning(
                        $"Transient error in {operationName} (attempt {retryCount}/{_maxRetries}): {ex.Message}. " +
                        $"Retrying in {delayMs}ms...");

                    await Task.Delay(delayMs);
                }
                catch (Exception ex) when (IsThrottlingError(ex) && retryCount < _maxRetries)
                {
                    retryCount++;
                    var delayMs = CalculateDelay(retryCount) * 2;

                    _logger.LogWarning(
                        $"Throttling error in {operationName} (attempt {retryCount}/{_maxRetries}): {ex.Message}. " +
                        $"Backing off for {delayMs}ms...");

                    await Task.Delay(delayMs);
                }
            }
        }

        private int CalculateDelay(int retryCount)
        {
            var exponentialDelay = (int)(_initialDelayMs * Math.Pow(_backoffMultiplier, retryCount - 1));
            var cappedDelay = Math.Min(exponentialDelay, _maxDelayMs);

            // Add jitter to prevent thundering herd
            var random = new Random();
            var jitter = random.Next(0, (int)(cappedDelay * 0.1));
            return cappedDelay + jitter;
        }

        private bool IsTransientError(Exception ex)
        {
            // Check for transient HTTP status codes
            if (ex is HttpRequestException httpEx)
            {
                return httpEx.StatusCode == HttpStatusCode.RequestTimeout ||
                       httpEx.StatusCode == HttpStatusCode.ServiceUnavailable ||
                       httpEx.StatusCode == HttpStatusCode.GatewayTimeout;
            }

            // Check for operation timeout
            if (ex is OperationCanceledException)
                return true;

            // Check for Azure service errors
            if (ex.InnerException != null)
                return IsTransientError(ex.InnerException);

            return false;
        }

        private bool IsThrottlingError(Exception ex)
        {
            // HTTP 429 Too Many Requests
            if (ex is HttpRequestException httpEx)
            {
                return (int?)httpEx.StatusCode == 429;
            }

            // Check error message for throttling indicators
            var message = ex.Message.ToLower();
            if (message.Contains("throttled") ||
                message.Contains("rate limit") ||
                message.Contains("too many requests"))
            {
                return true;
            }

            if (ex.InnerException != null)
                return IsThrottlingError(ex.InnerException);

            return false;
        }
    }
}
