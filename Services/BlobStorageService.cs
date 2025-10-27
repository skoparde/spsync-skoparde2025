using Azure.Storage.Blobs;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace SPSyncFunction
{
    public class BlobStorageService : IBlobStorageService
    {
        private readonly BlobContainerClient _containerClient;
        private readonly ILogger<BlobStorageService> _logger;

        public BlobStorageService(BlobContainerClient containerClient, ILogger<BlobStorageService> logger)
        {
            _containerClient = containerClient;
            _logger = logger;
        }

        /// <summary>
        /// Uploads a document to blob storage with metadata
        /// </summary>
        public async Task UploadDocumentAsync(Stream content, string fileName, Dictionary<string, string> metadata)
        {
            try
            {
                var blobClient = _containerClient.GetBlobClient(fileName);

                // Set content position to beginning
                content.Position = 0;

                // Upload blob with metadata
                await blobClient.UploadAsync(content, overwrite: true);

                // Set metadata on the blob
                if (metadata != null && metadata.Count > 0)
                {
                    await blobClient.SetMetadataAsync(metadata);
                    _logger.LogInformation($"Uploaded {fileName} with metadata to blob storage");
                }
                else
                {
                    _logger.LogInformation($"Uploaded {fileName} to blob storage");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error uploading document {fileName}: {ex.Message}", ex);
                throw;
            }
        }

        /// <summary>
        /// Checks if a document already exists in blob storage
        /// </summary>
        public async Task<bool> DocumentExistsAsync(string fileName)
        {
            try
            {
                var blobClient = _containerClient.GetBlobClient(fileName);
                return await blobClient.ExistsAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error checking if document exists {fileName}: {ex.Message}", ex);
                return false;
            }
        }
    }
}
