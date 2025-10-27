# Multi-Site Support Migration Guide

## Overview

SPSync has been updated to support synchronizing documents from **multiple SharePoint sites and drives simultaneously**. The single-site configuration has been completely replaced with a flexible multi-site architecture.

## Key Changes

### 1. New Models

#### `Models/SiteConfiguration.cs` (NEW)
- Represents a SharePoint site/drive combination
- Properties: `SiteId`, `DriveId`, `BlobContainerName`
- Replaces hardcoded environment variables for single site

### 2. New Services

#### `Services/IConfigurationService.cs` (NEW)
- Loads all site configurations from environment variables
- Supports two configuration formats (JSON or pipe-separated)
- Validates configurations on startup

#### `Services/ConfigurationService.cs` (NEW)
- Implementation of IConfigurationService
- Provides flexible configuration loading
- Supports fallback configuration formats

### 3. Updated Services

#### `Services/DocumentSyncService.cs`
**Breaking Changes:**
- `SyncSharePointDocumentsAsync()` now requires `SiteConfiguration` parameter
- Removed hardcoded `SHAREPOINT_SITE_ID` and `SHAREPOINT_DRIVE_ID` environment variable reading
- All methods now accept site configuration as parameter:
  - `SyncSharePointDocumentsAsync(SiteConfiguration siteConfig)`
  - `ResumeSyncAsync(SyncProgress progress, SiteConfiguration siteConfig)`
  - `ProcessDocumentsAsync(List<SharePointDocument> documents, SyncProgress progress, SiteConfiguration siteConfig)`

#### `Services/IDocumentSyncService.cs`
- Updated interface: `Task SyncSharePointDocumentsAsync(SiteConfiguration siteConfig);`

#### `TimerTriggerFunction.cs`
**Major Changes:**
- Now injected with `IConfigurationService`
- Removed single-site configuration reading
- Implements per-site iteration loop
- Independent error handling per site (failures don't block other sites)
- Aggregates results across all configured sites
- Logs success/failure counts for all sites

#### `Program.cs`
- Registered new `IConfigurationService` service
- Dependency chain: ConfigurationService → DocumentSyncService → TimerTriggerFunction

### 4. Updated Models

#### `Models/SyncProgress.cs`
- **No changes required** - already supports per-site tracking via `SharePointSiteId` and `SharePointDriveId`
- Each site maintains independent `sync-progress/{siteId}/{driveId}/progress.json`

#### `Services/BlobSyncProgressRepository.cs`
- **No changes required** - already supports per-site progress blobs

## Configuration Changes

### Before (Single Site)
```json
{
  "Values": {
    "AzureWebJobsStorage": "...",
    "SHAREPOINT_SITE_ID": "site-id",
    "SHAREPOINT_DRIVE_ID": "drive-id"
  }
}
```

### After (Multiple Sites)

**Option A: JSON Format (Recommended)**
```json
{
  "Values": {
    "AzureWebJobsStorage": "...",
    "SHAREPOINT_SITES_CONFIG": "[{\"SiteId\":\"site-1\",\"DriveId\":\"drive-1\",\"BlobContainerName\":\"documents\"},{\"SiteId\":\"site-2\",\"DriveId\":\"drive-2\",\"BlobContainerName\":\"documents\"}]"
  }
}
```

**Option B: Pipe-Separated Format**
```json
{
  "Values": {
    "AzureWebJobsStorage": "...",
    "SHAREPOINT_SITES": "site-1|drive-1|documents;site-2|drive-2|documents"
  }
}
```

## Behavior Changes

### Per-Site Progress Tracking
- Each site/drive pair has independent progress blob
- Format: `sync-progress/{siteId}/{driveId}/progress.json`
- Resuming syncs works independently per site

### Error Isolation
- If one site fails, others continue syncing
- Per-site error logging with detailed failure information
- Aggregate reporting of success/failure across all sites

### Retry & Recovery
- Each site maintains independent retry attempt count
- Circuit breaker state is independent per site
- Failed documents tracked per site

## Migration Steps for Users

1. **Update Configuration**
   - Replace `SHAREPOINT_SITE_ID` and `SHAREPOINT_DRIVE_ID` with:
     - Either `SHAREPOINT_SITES_CONFIG` (JSON), or
     - `SHAREPOINT_SITES` (pipe-separated)

2. **Update All Custom Extensions**
   - If you extended `IDocumentSyncService`, update to accept `SiteConfiguration`
   - If you call `SyncSharePointDocumentsAsync()`, pass site config

3. **Verify Permissions**
   - Entra ID app must have permissions for ALL configured sites
   - Use `Sites.Read.All` and `Files.Read.All` scopes

4. **Test Locally**
   ```bash
   dotnet build
   func start
   ```

5. **Deploy to Azure**
   - Update Function App Application Settings with new configuration
   - Deploy updated code

## Backward Compatibility

**None** - This is a breaking change. The single-site configuration approach has been completely replaced.

## Progress Blob Locations

Progress blobs are now organized per site:
```
sync-progress/
├── {siteId1}/
│   ├── {driveId1}/
│   │   └── progress.json
│   └── {driveId2}/
│       └── progress.json
├── {siteId2}/
│   └── {driveId1}/
│       └── progress.json
└── ...
```

## Logging Improvements

New log messages include site/drive information:
```
Starting SharePoint document sync for site {siteId}, drive {driveId}...
Found X site configurations to sync
Starting sync for site {siteId}, drive {driveId}
Sync batch completed - Successful sites: X, Failed sites: Y, Total sites: Z
```

## Benefits of Multi-Site Support

1. **Single Function for Multiple Sites**: One Azure Function App handles all sites
2. **Independent Progress Tracking**: Each site resumes from its own checkpoint
3. **Failure Isolation**: One site's failure doesn't block others
4. **Centralized Logging**: All sites' logs in one Application Insights instance
5. **Flexible Configuration**: JSON or pipe-separated format, easy to add/remove sites
6. **Aggregate Reporting**: See overall sync status across all sites

## Support for Multiple Blob Containers

Each site can optionally use a different blob container:
```json
{
  "SiteId": "site-1",
  "DriveId": "drive-1",
  "BlobContainerName": "site1-documents"
},
{
  "SiteId": "site-2",
  "DriveId": "drive-2",
  "BlobContainerName": "site2-documents"
}
```

If not specified, defaults to "documents".

## Testing Multi-Site Configuration

```csharp
// Example: Two sites
var config = JsonSerializer.Deserialize<List<SiteConfiguration>>(
  "[{\"SiteId\":\"site-1\",\"DriveId\":\"drive-1\"},{\"SiteId\":\"site-2\",\"DriveId\":\"drive-2\"}]"
);

// Verify count
Assert.AreEqual(2, config.Count);
```

## Questions?

Refer to updated README.md for:
- Configuration examples
- Architecture overview
- Troubleshooting guide
- Restartability & error recovery details
