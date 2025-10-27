using Azure.Storage.Blobs;
using Microsoft.Extensions.Logging;
using SPSyncFunction.Models;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace SPSyncFunction.Services
{
    /// <summary>
    /// Stores sync progress in Azure Blob Storage for restartability
    /// </summary>
    public class BlobSyncProgressRepository : ISyncProgressRepository
    {
        private readonly BlobContainerClient _containerClient;
        private readonly ILogger<BlobSyncProgressRepository> _logger;
        private const string ProgressBlobPrefix = "sync-progress";

        public BlobSyncProgressRepository(BlobContainerClient containerClient, ILogger<BlobSyncProgressRepository> logger)
        {
            _containerClient = containerClient;
            _logger = logger;
        }

        public async Task SaveProgressAsync(SyncProgress progress)
        {
            try
            {
                var blobName = $"{ProgressBlobPrefix}/{progress.SharePointSiteId}/{progress.SharePointDriveId}/progress.json";
                var blobClient = _containerClient.GetBlobClient(blobName);

                var json = JsonSerializer.Serialize(progress, new JsonSerializerOptions { WriteIndented = true });
                var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));

                await blobClient.UploadAsync(stream, overwrite: true);
                stream.Dispose();

                _logger.LogInformation($"Sync progress saved: {progress.Id}");
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error saving sync progress: {ex.Message}", ex);
                throw;
            }
        }

        public async Task<SyncProgress> GetLatestProgressAsync(string siteId, string driveId)
        {
            try
            {
                var blobName = $"{ProgressBlobPrefix}/{siteId}/{driveId}/progress.json";
                var blobClient = _containerClient.GetBlobClient(blobName);

                if (!await blobClient.ExistsAsync())
                {
                    return null;
                }

                using var stream = new MemoryStream();
                await blobClient.DownloadToAsync(stream);
                stream.Position = 0;

                using var reader = new StreamReader(stream);
                var json = await reader.ReadToEndAsync();
                var progress = JsonSerializer.Deserialize<SyncProgress>(json);

                _logger.LogInformation($"Retrieved sync progress: {progress?.Id}");
                return progress;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error retrieving sync progress: {ex.Message}", ex);
                return null;
            }
        }

        public async Task DeleteProgressAsync(string progressId)
        {
            try
            {
                // Since we store by siteId/driveId, we need to search and delete
                // For now, we'll just log this - in production you might want to add metadata
                _logger.LogInformation($"Progress record marked for cleanup: {progressId}");
                await Task.CompletedTask;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error deleting sync progress: {ex.Message}", ex);
                throw;
            }
        }

        public async Task<bool> HasInProgressSyncAsync(string siteId, string driveId)
        {
            try
            {
                var progress = await GetLatestProgressAsync(siteId, driveId);

                if (progress == null)
                    return false;

                // Check if progress is expired (older than 2 hours)
                if (progress.IsExpired(120))
                {
                    _logger.LogWarning($"Found expired sync progress: {progress.Id}");
                    return false;
                }

                // Check if status indicates an in-progress sync
                return progress.Status == SyncStatus.InProgress || progress.Status == SyncStatus.Retrying;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error checking for in-progress sync: {ex.Message}", ex);
                return false;
            }
        }
    }
}
