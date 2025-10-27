using Microsoft.Graph;
using Microsoft.Extensions.Logging;
using SPSyncFunction.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace SPSyncFunction
{
    public class SharePointService : ISharePointService
    {
        private readonly GraphServiceClient _graphClient;
        private readonly ILogger<SharePointService> _logger;
        private readonly RetryPolicy _retryPolicy;
        private readonly CircuitBreaker _circuitBreaker;

        public SharePointService(GraphServiceClient graphClient, ILogger<SharePointService> logger)
        {
            _graphClient = graphClient;
            _logger = logger;
            _retryPolicy = new RetryPolicy(logger, maxRetries: 5, initialDelayMs: 1000, maxDelayMs: 60000);
            _circuitBreaker = new CircuitBreaker(logger, failureThreshold: 3, successThreshold: 2, timeoutSeconds: 300);
        }

        /// <summary>
        /// Retrieves all documents from a SharePoint library with retry logic and circuit breaker
        /// </summary>
        public async Task<List<SharePointDocument>> GetDocumentsFromLibraryAsync(string siteId, string libraryId)
        {
            return await _retryPolicy.ExecuteAsync(async () =>
            {
                return await _circuitBreaker.ExecuteAsync(async () =>
                {
                    return await GetDocumentsFromLibraryInternalAsync(siteId, libraryId);
                }, "GetDocumentsFromLibrary");
            }, "GetDocumentsFromLibrary");
        }

        private async Task<List<SharePointDocument>> GetDocumentsFromLibraryInternalAsync(string siteId, string libraryId)
        {
            try
            {
                var documents = new List<SharePointDocument>();

                // Get all items from the library
                var driveItems = await _graphClient
                    .Drives[libraryId]
                    .Items["root"]
                    .Children
                    .GetAsync(requestConfiguration =>
                    {
                        requestConfiguration.QueryParameters.Filter = "file ne null"; // Only files
                        requestConfiguration.QueryParameters.Top = 999; // Batch size
                    });

                if (driveItems?.Value != null)
                {
                    foreach (var item in driveItems.Value)
                    {
                        if (item.File != null)
                        {
                            var document = new SharePointDocument
                            {
                                Id = item.Id,
                                Name = item.Name,
                                WebUrl = item.WebUrl,
//                                CreatedDateTime = item.CreatedDateTime.Value.LocalDateTime ?? DateTime.MinValue,
  //                              LastModifiedDateTime = item.LastModifiedDateTime ?? DateTime.MinValue,
                                Size = item.Size ?? 0,
                                MimeType = item.File.MimeType ?? "application/octet-stream",
                                Metadata = new Dictionary<string, object>
                                {
                                    { "CreatedBy", item.CreatedBy?.User?.DisplayName ?? "Unknown" },
                                    { "LastModifiedBy", item.LastModifiedBy?.User?.DisplayName ?? "Unknown" },
                                    { "WebUrl", item.WebUrl },
                                    { "DriveId", libraryId },
                                    { "SiteId", siteId },
                                    { "ItemId", item.Id }
                                }
                            };

                            documents.Add(document);
                        }
                    }

                    _logger.LogInformation($"Retrieved {documents.Count} documents from SharePoint library");
                }

                // Handle pagination if needed
                while (driveItems?.OdataNextLink != null)
                {
                    driveItems = await _graphClient
                        
                        .Drives[libraryId]
                        .Items["root"]
                        .Children
                        .GetAsync(requestConfiguration =>
                        {
                            requestConfiguration.QueryParameters.Filter = "file ne null";
                            requestConfiguration.QueryParameters.Top = 999;
                        });

                    if (driveItems?.Value != null)
                    {
                        foreach (var item in driveItems.Value)
                        {
                            if (item.File != null)
                            {
                                var document = new SharePointDocument
                                {
                                    Id = item.Id,
                                    Name = item.Name,
                                    WebUrl = item.WebUrl,
                                 //   CreatedDateTime = item.CreatedDateTime ?? DateTime.MinValue,
                                  //  LastModifiedDateTime = item.LastModifiedDateTime ?? DateTime.MinValue,
                                    Size = item.Size ?? 0,
                                    MimeType = item.File.MimeType ?? "application/octet-stream",
                                    Metadata = new Dictionary<string, object>
                                    {
                                        { "CreatedBy", item.CreatedBy?.User?.DisplayName ?? "Unknown" },
                                        { "LastModifiedBy", item.LastModifiedBy?.User?.DisplayName ?? "Unknown" },
                                        { "WebUrl", item.WebUrl },
                                        { "DriveId", libraryId },
                                        { "SiteId", siteId },
                                        { "ItemId", item.Id }
                                    }
                                };

                                documents.Add(document);
                            }
                        }
                    }
                }

                return documents;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error retrieving documents from SharePoint: {ex.Message}", ex);
                throw;
            }
        }

        /// <summary>
        /// Downloads a document from SharePoint with retry logic and circuit breaker
        /// </summary>
        public async Task<Stream> DownloadDocumentAsync(string driveId, string itemId)
        {
            return await _retryPolicy.ExecuteAsync(async () =>
            {
                return await _circuitBreaker.ExecuteAsync(async () =>
                {
                    return await DownloadDocumentInternalAsync(driveId, itemId);
                }, "DownloadDocument");
            }, "DownloadDocument");
        }

        private async Task<Stream> DownloadDocumentInternalAsync(string driveId, string itemId)
        {
            try
            {
                var stream = await _graphClient
                    .Drives[driveId]
                    .Items[itemId]
                    .Content
                    .GetAsync();

                return stream;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error downloading document {itemId}: {ex.Message}", ex);
                throw;
            }
        }
    }
}
