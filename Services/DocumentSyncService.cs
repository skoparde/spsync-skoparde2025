using Microsoft.Extensions.Logging;
using SPSyncFunction.Models;
using SPSyncFunction.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SPSyncFunction
{
    public class DocumentSyncService : IDocumentSyncService
    {
        private readonly ISharePointService _sharePointService;
        private readonly IBlobStorageService _blobStorageService;
        private readonly ISyncProgressRepository _progressRepository;
        private readonly ILogger<DocumentSyncService> _logger;

        // Configuration - update these with your actual values or use environment variables
        private readonly string _sharePointSiteId;
        private readonly string _sharePointDriveId;

        public DocumentSyncService(
            ISharePointService sharePointService,
            IBlobStorageService blobStorageService,
            ISyncProgressRepository progressRepository,
            ILogger<DocumentSyncService> logger)
        {
            _sharePointService = sharePointService;
            _blobStorageService = blobStorageService;
            _progressRepository = progressRepository;
            _logger = logger;

            // Read from environment variables
            _sharePointSiteId = Environment.GetEnvironmentVariable("SHAREPOINT_SITE_ID")
                ?? throw new InvalidOperationException("SHAREPOINT_SITE_ID environment variable is required");
            _sharePointDriveId = Environment.GetEnvironmentVariable("SHAREPOINT_DRIVE_ID")
                ?? throw new InvalidOperationException("SHAREPOINT_DRIVE_ID environment variable is required");
        }

        /// <summary>
        /// Main sync method that pulls documents from SharePoint and uploads to blob storage
        /// Supports restartability with checkpointing
        /// </summary>
        public async Task SyncSharePointDocumentsAsync()
        {
            SyncProgress progress = null;

            try
            {
                _logger.LogInformation("Starting SharePoint document sync...");

                // Check for and recover from previous failed sync
                progress = await _progressRepository.GetLatestProgressAsync(_sharePointSiteId, _sharePointDriveId);

                if (progress != null && !progress.IsExpired())
                {
                    if (progress.Status == SyncStatus.InProgress || progress.Status == SyncStatus.Retrying)
                    {
                        _logger.LogWarning($"Recovering from previous sync attempt (ID: {progress.Id})");
                        _logger.LogInformation($"Progress: {progress.ProcessedDocuments}/{progress.TotalDocuments} documents processed");

                        // Resume sync from checkpoint
                        await ResumeSyncAsync(progress);
                        return;
                    }
                }

                // Start fresh sync
                progress = new SyncProgress
                {
                    StartTime = DateTime.UtcNow,
                    Status = SyncStatus.InProgress,
                    SharePointSiteId = _sharePointSiteId,
                    SharePointDriveId = _sharePointDriveId,
                    RetryAttempt = 0
                };

                // Get all documents from SharePoint library
                var documents = await _sharePointService.GetDocumentsFromLibraryAsync(
                    _sharePointSiteId,
                    _sharePointDriveId);

                progress.TotalDocuments = documents.Count;
                progress.LastUpdateTime = DateTime.UtcNow;
                await _progressRepository.SaveProgressAsync(progress);

                _logger.LogInformation($"Found {documents.Count} documents to sync");

                if (documents.Count == 0)
                {
                    progress.Status = SyncStatus.Completed;
                    progress.LastUpdateTime = DateTime.UtcNow;
                    await _progressRepository.SaveProgressAsync(progress);
                    _logger.LogInformation("No documents to sync");
                    return;
                }

                // Process each document
                await ProcessDocumentsAsync(documents, progress);

                // Finalize sync
                progress.Status = progress.FailedDocuments > 0 ? SyncStatus.PartiallyCompleted : SyncStatus.Completed;
                progress.LastUpdateTime = DateTime.UtcNow;
                await _progressRepository.SaveProgressAsync(progress);

                _logger.LogInformation(
                    $"Sync completed - Uploaded: {progress.UploadedDocuments}, Skipped: {progress.SkippedDocuments}, Failed: {progress.FailedDocuments}");
            }
            catch (Exception ex)
            {
                if (progress != null)
                {
                    progress.Status = SyncStatus.Failed;
                    progress.LastError = ex.Message;
                    progress.LastUpdateTime = DateTime.UtcNow;
                    await _progressRepository.SaveProgressAsync(progress);
                }

                _logger.LogError($"Critical error during document sync: {ex.Message}", ex);
                throw;
            }
        }

        /// <summary>
        /// Resumes a sync operation from a checkpoint
        /// </summary>
        private async Task ResumeSyncAsync(SyncProgress progress)
        {
            try
            {
                progress.Status = SyncStatus.Retrying;
                progress.RetryAttempt++;
                progress.LastUpdateTime = DateTime.UtcNow;
                await _progressRepository.SaveProgressAsync(progress);

                _logger.LogInformation($"Resuming sync - Retry attempt {progress.RetryAttempt}");

                // Get all documents again (in case new ones were added)
                var documents = await _sharePointService.GetDocumentsFromLibraryAsync(
                    _sharePointSiteId,
                    _sharePointDriveId);

                // Filter to only unprocessed documents
                var unprocessedDocs = documents
                    .Where(d => !progress.ProcessedDocumentIds.Contains(d.Id))
                    .ToList();

                _logger.LogInformation($"Found {unprocessedDocs.Count} unprocessed documents to continue syncing");

                if (unprocessedDocs.Count == 0)
                {
                    progress.Status = SyncStatus.Completed;
                    progress.LastUpdateTime = DateTime.UtcNow;
                    await _progressRepository.SaveProgressAsync(progress);
                    return;
                }

                // Process remaining documents
                await ProcessDocumentsAsync(unprocessedDocs, progress);

                // Finalize
                progress.Status = progress.FailedDocuments > 0 ? SyncStatus.PartiallyCompleted : SyncStatus.Completed;
                progress.LastUpdateTime = DateTime.UtcNow;
                await _progressRepository.SaveProgressAsync(progress);

                _logger.LogInformation($"Sync resumed successfully - Uploaded: {progress.UploadedDocuments}, Failed: {progress.FailedDocuments}");
            }
            catch (Exception ex)
            {
                progress.Status = SyncStatus.Failed;
                progress.LastError = $"Resumed sync failed: {ex.Message}";
                progress.LastUpdateTime = DateTime.UtcNow;
                await _progressRepository.SaveProgressAsync(progress);

                _logger.LogError($"Error resuming sync: {ex.Message}", ex);
                throw;
            }
        }

        /// <summary>
        /// Processes documents with progress tracking
        /// </summary>
        private async Task ProcessDocumentsAsync(List<SharePointDocument> documents, SyncProgress progress)
        {
            foreach (var document in documents)
            {
                try
                {
                    // Check if document already exists in blob storage
                    var exists = await _blobStorageService.DocumentExistsAsync(document.Name);

                    if (exists)
                    {
                        _logger.LogInformation($"Document {document.Name} already exists in blob storage, skipping");
                        progress.SkippedDocuments++;
                        progress.ProcessedDocuments++;
                        progress.ProcessedDocumentIds.Add(document.Id);
                        progress.LastUpdateTime = DateTime.UtcNow;
                        await _progressRepository.SaveProgressAsync(progress);
                        continue;
                    }

                    // Download document from SharePoint
                    var documentStream = await _sharePointService.DownloadDocumentAsync(
                        _sharePointDriveId,
                        document.Id);

                    // Prepare metadata for blob
                    var metadata = new Dictionary<string, string>();
                    foreach (var kvp in document.Metadata)
                    {
                        metadata[kvp.Key] = kvp.Value?.ToString() ?? string.Empty;
                    }

                    metadata["SyncDate"] = DateTime.UtcNow.ToString("O");
                    metadata["OriginalSize"] = document.Size.ToString();
                    metadata["MimeType"] = document.MimeType;

                    // Upload to blob storage
                    await _blobStorageService.UploadDocumentAsync(documentStream, document.Name, metadata);

                    progress.UploadedDocuments++;
                    progress.ProcessedDocuments++;
                    progress.ProcessedDocumentIds.Add(document.Id);
                    progress.LastUpdateTime = DateTime.UtcNow;
                    await _progressRepository.SaveProgressAsync(progress);

                    _logger.LogInformation($"Successfully uploaded: {document.Name}");

                    // Dispose stream after upload
                    documentStream?.Dispose();
                }
                catch (Exception ex)
                {
                    progress.FailedDocuments++;
                    progress.ProcessedDocuments++;
                    progress.ProcessedDocumentIds.Add(document.Id);

                    var failedInfo = new FailedDocumentInfo
                    {
                        DocumentId = document.Id,
                        DocumentName = document.Name,
                        ErrorMessage = ex.Message,
                        FailedTime = DateTime.UtcNow,
                        RetryCount = progress.FailedDocuments_Info
                            .Where(f => f.DocumentId == document.Id)
                            .Count() + 1
                    };

                    progress.FailedDocuments_Info.Add(failedInfo);
                    progress.LastUpdateTime = DateTime.UtcNow;
                    await _progressRepository.SaveProgressAsync(progress);

                    _logger.LogError($"Failed to sync document {document.Name}: {ex.Message}", ex);
                    // Continue with next document
                }
            }
        }
    }
}
