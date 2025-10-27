using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SPSyncFunction.Services;
using SPSyncFunction.Models;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SPSyncFunction
{
    public class TimerTriggerFunction
    {
        private readonly IDocumentSyncService _documentSyncService;
        private readonly ISyncProgressRepository _progressRepository;
        private readonly IConfigurationService _configurationService;
        private readonly ILogger<TimerTriggerFunction> _logger;

        public TimerTriggerFunction(
            IDocumentSyncService documentSyncService,
            ISyncProgressRepository progressRepository,
            IConfigurationService configurationService,
            ILogger<TimerTriggerFunction> logger)
        {
            _documentSyncService = documentSyncService;
            _progressRepository = progressRepository;
            _configurationService = configurationService;
            _logger = logger;
        }

        /// <summary>
        /// Timer trigger function that runs every hour
        /// Coordinates sync for multiple sites with restart capability
        /// CRON: 0 0 * * * * (every hour at minute 0)
        /// </summary>
        [Function("TimerTriggerDocumentSync")]
        public async Task Run([TimerTrigger("0 0 * * * *")] TimerInfo myTimer)
        {
            _logger.LogInformation($"Document sync function triggered at: {DateTime.UtcNow}");

            try
            {
                // Load all site configurations
                var siteConfigs = await _configurationService.GetSiteConfigurationsAsync();
                _logger.LogInformation($"Found {siteConfigs.Count} site configurations to sync");

                var successCount = 0;
                var failureCount = 0;

                // Sync each site
                foreach (var siteConfig in siteConfigs)
                {
                    try
                    {
                        _logger.LogInformation($"Starting sync for site {siteConfig.SiteId}, drive {siteConfig.DriveId}");

                        // Check for previous sync status
                        var previousProgress = await _progressRepository.GetLatestProgressAsync(
                            siteConfig.SiteId,
                            siteConfig.DriveId);

                        if (previousProgress != null && !previousProgress.IsExpired())
                        {
                            if (previousProgress.Status == SyncStatus.InProgress || previousProgress.Status == SyncStatus.Retrying)
                            {
                                _logger.LogWarning(
                                    $"Previous sync still in progress for {siteConfig.SiteId} (ID: {previousProgress.Id}, Retry: {previousProgress.RetryAttempt}). " +
                                    $"Progress: {previousProgress.ProcessedDocuments}/{previousProgress.TotalDocuments}. " +
                                    "Allowing sync service to handle recovery.");
                            }
                            else if (previousProgress.Status == SyncStatus.Failed)
                            {
                                _logger.LogWarning(
                                    $"Previous sync failed for {siteConfig.SiteId} (ID: {previousProgress.Id}). " +
                                    $"Error: {previousProgress.LastError}. " +
                                    "Attempting fresh sync...");
                            }
                        }

                        // Execute sync for this site - will handle recovery automatically
                        await _documentSyncService.SyncSharePointDocumentsAsync(siteConfig);

                        // Get final status for this site
                        var finalProgress = await _progressRepository.GetLatestProgressAsync(
                            siteConfig.SiteId,
                            siteConfig.DriveId);

                        if (finalProgress != null)
                        {
                            _logger.LogInformation(
                                $"Document sync completed for site {siteConfig.SiteId} at: {DateTime.UtcNow} - " +
                                $"Status: {finalProgress.Status}, " +
                                $"Uploaded: {finalProgress.UploadedDocuments}, " +
                                $"Skipped: {finalProgress.SkippedDocuments}, " +
                                $"Failed: {finalProgress.FailedDocuments}");

                            if (finalProgress.Status == SyncStatus.Completed || finalProgress.Status == SyncStatus.PartiallyCompleted)
                            {
                                successCount++;
                            }
                            else
                            {
                                failureCount++;
                            }
                        }
                        else
                        {
                            _logger.LogInformation($"Document sync completed successfully for site {siteConfig.SiteId} at: {DateTime.UtcNow}");
                            successCount++;
                        }
                    }
                    catch (Exception ex)
                    {
                        failureCount++;
                        _logger.LogError($"Error syncing site {siteConfig.SiteId}: {ex.Message}", ex);
                        // Continue with next site - don't throw
                    }
                }

                // Log aggregate results
                _logger.LogInformation(
                    $"Sync batch completed at: {DateTime.UtcNow} - " +
                    $"Successful sites: {successCount}, " +
                    $"Failed sites: {failureCount}, " +
                    $"Total sites: {siteConfigs.Count}");
            }
            catch (Exception ex)
            {
                _logger.LogError($"Critical error during document sync function: {ex.Message}", ex);

                // Log for monitoring/alerting
                _logger.LogError(
                    $"Sync function failed with critical error. Exception type: {ex.GetType().Name}. " +
                    "The sync will be retried on the next scheduled trigger.");

                // Don't throw - let the function complete so next timer trigger can attempt recovery
            }

            if (myTimer.IsPastDue)
            {
                _logger.LogWarning("Timer is running late! Consider increasing the time allowed for sync operations.");
            }
        }
    }
}
