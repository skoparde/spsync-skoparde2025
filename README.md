# SharePoint to Azure Blob Storage Sync Function

This Azure Functions project automatically syncs documents from multiple SharePoint libraries across multiple sites to Azure Blob Storage on a scheduled timer (every hour).

## Features

- **Multi-Site Support**: Sync documents from multiple SharePoint sites and drives simultaneously
- **Timer Trigger**: Runs every hour using CRON expression `0 0 * * * *`
- **SharePoint Integration**: Uses Microsoft Graph API to retrieve documents from SharePoint libraries
- **Blob Storage Upload**: Uploads documents to Azure Blob Storage with metadata
- **Metadata Tracking**: Stores document metadata including creation info, modification details, and sync timestamp
- **Error Handling**: Comprehensive logging and error management with per-site isolation
- **Duplicate Prevention**: Checks if documents already exist before uploading
- **Restartability**: Automatically recovers from network failures and throttling with:
  - Exponential backoff retry policy
  - Circuit breaker pattern for service resilience
  - Sync progress checkpointing (per site/drive)
  - Automatic resume from failure point
  - Up to 5 retries per operation with configurable delays
- **Aggregate Reporting**: Tracks success/failure counts across all configured sites

## Prerequisites

1. Visual Studio 2022 or later (with Azure development workload)
2. Azure Storage Account
3. Azure Function App
4. SharePoint Online with document library
5. Microsoft Entra ID (Azure AD) application registration

## Setup Instructions

### 1. Azure Resources

Create the following Azure resources:
- Azure Storage Account (for blob storage)
- Azure Function App (Windows or Linux)
- Ensure your storage account has a `documents` container

### 2. Microsoft Entra ID App Registration

1. Go to [Azure Portal](https://portal.azure.com)
2. Navigate to Azure Active Directory → App registrations → New registration
3. Name: `SPSyncFunction`
4. Account type: Single tenant
5. Under API permissions, add:
   - `Sites.Read.All` (Microsoft Graph)
   - `Files.Read.All` (Microsoft Graph)

6. Create a client secret and note the value
7. Create a certificate or use client secret for authentication

### 3. SharePoint Configuration

1. Get your SharePoint Site ID:
   ```
   https://graph.microsoft.com/v1.0/sites/root
   ```

2. Get your Document Library Drive ID:
   ```
   https://graph.microsoft.com/v1.0/sites/{site-id}/drives
   ```

### 4. Project Configuration

Update `local.settings.json` with your values. You can configure sites using either JSON format or pipe-separated format:

**Option A: JSON Format (Recommended)**

```json
{
  "Values": {
    "AzureWebJobsStorage": "DefaultEndpointsProtocol=https;AccountName=<storage-account>;AccountKey=<key>;EndpointSuffix=core.windows.net",
    "SHAREPOINT_SITES_CONFIG": "[{\"SiteId\":\"<site-id-1>\",\"DriveId\":\"<drive-id-1>\",\"BlobContainerName\":\"documents\"},{\"SiteId\":\"<site-id-2>\",\"DriveId\":\"<drive-id-2>\",\"BlobContainerName\":\"documents\"}]"
  }
}
```

**Option B: Pipe-Separated Format**

```json
{
  "Values": {
    "AzureWebJobsStorage": "DefaultEndpointsProtocol=https;AccountName=<storage-account>;AccountKey=<key>;EndpointSuffix=core.windows.net",
    "SHAREPOINT_SITES": "site-id-1|drive-id-1|documents;site-id-2|drive-id-2|documents"
  }
}
```

Format: `SiteId|DriveId|ContainerName` separated by semicolons. Container name is optional (defaults to "documents").

### 5. Local Development

```bash
# Install Azure Functions Core Tools
# https://learn.microsoft.com/en-us/azure/azure-functions/functions-run-local

# Install project dependencies
dotnet restore

# Build the project
dotnet build

# Run locally
func start
```

### 6. Deploy to Azure

```bash
# Publish to Azure
dotnet publish -c Release

# Deploy using func CLI
func azure functionapp publish <your-function-app-name>
```

## Configuration

### Environment Variables

Set these in your Function App Application Settings:

| Variable | Description | Example |
|----------|-------------|---------|
| `AzureWebJobsStorage` | Storage connection string | `DefaultEndpointsProtocol=https;...` |
| `SHAREPOINT_SITES_CONFIG` | JSON array of site configurations (Recommended) | `[{"SiteId":"...", "DriveId":"...", "BlobContainerName":"documents"}]` |
| `SHAREPOINT_SITES` | Pipe-separated site configurations (Alternative) | `siteId1\|driveId1\|container1;siteId2\|driveId2\|container2` |

**Note**: Use either `SHAREPOINT_SITES_CONFIG` (JSON) or `SHAREPOINT_SITES` (pipe-separated), not both.

### Timer Schedule

The function runs on a CRON schedule. Edit `TimerTriggerFunction.cs` to change the schedule:

```csharp
[Function("TimerTriggerDocumentSync")]
public async Task Run([TimerTrigger("0 0 * * * *")] TimerInfo myTimer)
// Format: {second} {minute} {hour} {day} {month} {day-of-week}
```

Common examples:
- `0 0 * * * *` - Every hour at minute 0
- `0 */2 * * * *` - Every 2 hours
- `0 0 0 * * *` - Daily at midnight
- `0 0 12 * * MON-FRI` - Weekdays at noon

## Architecture

### Services

1. **IConfigurationService / ConfigurationService**
   - Loads site configurations from environment variables
   - Supports JSON and pipe-separated configuration formats
   - Validates configurations and provides multi-site list

2. **ISharePointService / SharePointService**
   - Retrieves documents from SharePoint using Microsoft Graph API
   - Downloads document content
   - Extracts metadata

3. **IBlobStorageService / BlobStorageService**
   - Uploads documents to Azure Blob Storage
   - Sets blob metadata
   - Checks for existing documents

4. **IDocumentSyncService / DocumentSyncService**
   - Orchestrates the sync process for a specific site
   - Handles document processing loop
   - Tracks upload/skip/failure statistics
   - Supports per-site configuration

5. **TimerTriggerFunction**
   - Azure Function timer trigger
   - Initiates document sync on schedule
   - Iterates through all configured sites
   - Isolates per-site failures to prevent blocking other sites
   - Aggregates and reports results across all sites

## NuGet Dependencies

- `Microsoft.Azure.Functions.Worker` - Core Functions runtime
- `Microsoft.Azure.Functions.Worker.Sdk` - Functions SDK
- `Azure.Storage.Blobs` - Blob Storage client
- `Microsoft.Graph` - Microsoft Graph API client
- `Azure.Identity` - Authentication (DefaultAzureCredential)

## Logging

The function uses structured logging via ILogger. Logs appear in:
- Local: Console output during `func start`
- Cloud: Application Insights in Azure Portal

Monitor logs:
```bash
func azure functionapp logstream <your-function-app-name>
```

## Metadata Stored

For each synced document, the following metadata is stored in Azure Blob Storage:

```json
{
  "CreatedBy": "John Doe",
  "LastModifiedBy": "Jane Smith",
  "WebUrl": "https://contoso.sharepoint.com/sites/...",
  "DriveId": "b12345abcde",
  "SiteId": "contoso.sharepoint.com,12345,abcde",
  "ItemId": "document-id",
  "SyncDate": "2024-01-15T10:30:00.0000000Z",
  "OriginalSize": "1024000",
  "MimeType": "application/pdf"
}
```

## Troubleshooting

### Configuration Errors
- Ensure `SHAREPOINT_SITES_CONFIG` or `SHAREPOINT_SITES` is set (but not both)
- Validate JSON format in `SHAREPOINT_SITES_CONFIG` if using JSON format
- Check that SiteId and DriveId are not empty strings

### Authentication Issues
- Ensure your Entra ID app has proper permissions granted
- Verify DefaultAzureCredential is working (use `az login` for local testing)
- Permissions must be granted for all configured sites

### SharePoint Not Found
- Verify Site ID and Drive ID are correct for each configured site
- Ensure the user/app has read access to each library
- Check that drive IDs are still valid if sites were renamed

### Blob Upload Fails
- Check blob storage connection string
- Ensure storage account has the configured blob containers
- Verify storage account access policies

### Multi-Site Sync Issues
- **One site failing blocks others**: No - the function isolates failures per site. Other sites continue syncing.
- **Progress not saving**: Check that progress blobs are being written to `sync-progress/{siteId}/{driveId}/progress.json`
- **Need to resync a specific site**: Delete the progress blob for that site, next trigger will start fresh

## Restartability & Error Recovery

This implementation is designed to handle transient failures automatically:

### Automatic Recovery Features

- **Retry Policy**: Up to 5 automatic retries with exponential backoff for transient errors
  - HTTP 408, 503, 504 (timeouts, service unavailable)
  - HTTP 429 (throttling) with doubled backoff
  - Network timeouts and cancellations

- **Circuit Breaker**: Prevents cascading failures when services are struggling
  - Opens after 3 consecutive failures
  - Enters half-open state after 5 minutes
  - Closes after 2 successful operations

- **Progress Checkpointing**: Sync state persisted to blob storage
  - Resumes from exact failure point
  - Tracks processed documents to prevent duplicates
  - Supports recovery across function restarts/cold starts

- **Timer-Based Retry Coordination**: Each hourly trigger can detect and resume incomplete syncs

For detailed information, see [RESTART_IMPLEMENTATION.md](RESTART_IMPLEMENTATION.md)

### What Happens if Sync Fails

1. **Transient Error (network issue)**: Automatically retried with exponential backoff
2. **Throttling (HTTP 429)**: Special handling with longer delays
3. **Persistent Error**: Logged and tracked, sync paused for that document
4. **Function Timeout**: Progress saved, next trigger resumes from checkpoint
5. **Service Outage**: Circuit breaker opens to prevent wasted retries
6. **Site-Specific Failure**: Other sites continue syncing, failed site logs error

Next timer trigger will:
- Detect incomplete syncs from previous attempts (per site)
- Resume processing remaining documents for each site
- Skip already-processed documents
- Continue until completion or next failure
- Independent recovery for each site (failure in one site doesn't block others)

### Multi-Site Progress Tracking

Each site/drive combination has independent progress tracking:
- Progress blob location: `sync-progress/{siteId}/{driveId}/progress.json`
- Sites are synced sequentially in a single function execution
- Each site tracks: documents processed, uploaded, skipped, failed
- If one site fails, others are unaffected (failure is isolated)
- Failed documents are logged per site with error details

## Support

For issues or questions:
1. Check Azure Function App logs in Portal
2. Review Application Insights for detailed traces
3. Verify all configuration values are correct
4. See [RESTART_IMPLEMENTATION.md](RESTART_IMPLEMENTATION.md) for troubleshooting

## License

MIT
