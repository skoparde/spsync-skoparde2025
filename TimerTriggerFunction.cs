using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SPSyncFunction.Services;
using SPSyncFunction.Models;
using System;
using System.Threading.Tasks;

namespace SPSyncFunction
{
    public class TimerTriggerFunction
    {
        private readonly IDocumentSyncService _documentSyncService;
        private readonly ISyncProgressRepository _progressRepository;
        private readonly ILogger<TimerTriggerFunction> _logger;
        private readonly string _sharePointSiteId;
        private readonly string _sharePointDriveId;

        public TimerTriggerFunction(
            IDocumentSyncService documentSyncService,
            ISyncProgressRepository progressRepository,
            ILogger<TimerTriggerFunction> logger)
        {
            _documentSyncService = documentSyncService;
            _progressRepository = progressRepository;
            _logger = logger;

            _sharePointSiteId = Environment.GetEnvironmentVariable("SHAREPOINT_SITE_ID")
                ?? throw new InvalidOperationException("SHAREPOINT_SITE_ID is not configured");
            _sharePointDriveId = Environment.GetEnvironmentVariable("SHAREPOINT_DRIVE_ID")
                ?? throw new InvalidOperationException("SHAREPOINT_DRIVE_ID is not configured");
        }

        /// <summary>
        /// Timer trigger function that runs every hour
        /// Coordinates sync with restart capability
        /// CRON: 0 0 * * * * (every hour at minute 0)
        /// </summary>
        [Function("TimerTriggerDocumentSync")]
        public async Task Run([TimerTrigger("0 0 * * * *")] TimerInfo myTimer)
        {
            _logger.LogInformation($"Document sync function triggered at: {DateTime.UtcNow}");

            try
            {
                // Check for previous sync status
                var previousProgress = await _progressRepository.GetLatestProgressAsync(
                    _sharePointSiteId,
                    _sharePointDriveId);

                if (previousProgress != null && !previousProgress.IsExpired())
                {
                    if (previousProgress.Status == SyncStatus.InProgress || previousProgress.Status == SyncStatus.Retrying)
                    {
                        _logger.LogWarning(
                            $"Previous sync still in progress (ID: {previousProgress.Id}, Retry: {previousProgress.RetryAttempt}). " +
                            $"Progress: {previousProgress.ProcessedDocuments}/{previousProgress.TotalDocuments}. " +
                            "Allowing sync service to handle recovery.");
                    }
                    else if (previousProgress.Status == SyncStatus.Failed)
                    {
                        _logger.LogWarning(
                            $"Previous sync failed (ID: {previousProgress.Id}). " +
                            $"Error: {previousProgress.LastError}. " +
                            "Attempting fresh sync...");
                    }
                }

                // Execute sync - will handle recovery automatically
                await _documentSyncService.SyncSharePointDocumentsAsync();

                // Get final status
                var finalProgress = await _progressRepository.GetLatestProgressAsync(
                    _sharePointSiteId,
                    _sharePointDriveId);

                if (finalProgress != null)
                {
                    _logger.LogInformation(
                        $"Document sync completed at: {DateTime.UtcNow} - " +
                        $"Status: {finalProgress.Status}, " +
                        $"Uploaded: {finalProgress.UploadedDocuments}, " +
                        $"Skipped: {finalProgress.SkippedDocuments}, " +
                        $"Failed: {finalProgress.FailedDocuments}");
                }
                else
                {
                    _logger.LogInformation($"Document sync completed successfully at: {DateTime.UtcNow}");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error during document sync: {ex.Message}", ex);

                // Log for monitoring/alerting
                _logger.LogError(
                    $"Sync function failed. Exception type: {ex.GetType().Name}. " +
                    "The sync will be retried on the next scheduled trigger.");

                // Don't throw - let the function complete so next timer trigger can attempt recovery
                // Unless you want the Functions runtime to handle retries
            }

            if (myTimer.IsPastDue)
            {
                _logger.LogWarning("Timer is running late! Consider increasing the time allowed for sync operations.");
            }
        }
    }
}
