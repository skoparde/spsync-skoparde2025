# SharePoint to Azure Blob Storage Sync Function

This Azure Functions project automatically syncs documents from a SharePoint library to Azure Blob Storage on a scheduled timer (every hour).

## Features

- **Timer Trigger**: Runs every hour using CRON expression `0 0 * * * *`
- **SharePoint Integration**: Uses Microsoft Graph API to retrieve documents from a SharePoint library
- **Blob Storage Upload**: Uploads documents to Azure Blob Storage with metadata
- **Metadata Tracking**: Stores document metadata including creation info, modification details, and sync timestamp
- **Error Handling**: Comprehensive logging and error management
- **Duplicate Prevention**: Checks if documents already exist before uploading
- **Restartability**: Automatically recovers from network failures and throttling with:
  - Exponential backoff retry policy
  - Circuit breaker pattern for service resilience
  - Sync progress checkpointing
  - Automatic resume from failure point
  - Up to 5 retries per operation with configurable delays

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

Update `local.settings.json` with your values:

```json
{
  "Values": {
    "AzureWebJobsStorage": "DefaultEndpointsProtocol=https;AccountName=<storage-account>;AccountKey=<key>;EndpointSuffix=core.windows.net",
    "SHAREPOINT_SITE_ID": "<your-site-id>",
    "SHAREPOINT_DRIVE_ID": "<your-drive-id>"
  }
}
```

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
| `SHAREPOINT_SITE_ID` | SharePoint site ID | `contoso.sharepoint.com,12345,abcde` |
| `SHAREPOINT_DRIVE_ID` | Document library drive ID | `b12345abcde` |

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

1. **ISharePointService / SharePointService**
   - Retrieves documents from SharePoint using Microsoft Graph API
   - Downloads document content
   - Extracts metadata

2. **IBlobStorageService / BlobStorageService**
   - Uploads documents to Azure Blob Storage
   - Sets blob metadata
   - Checks for existing documents

3. **IDocumentSyncService / DocumentSyncService**
   - Orchestrates the sync process
   - Handles document processing loop
   - Tracks upload/skip/failure statistics

4. **TimerTriggerFunction**
   - Azure Function timer trigger
   - Initiates document sync on schedule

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

### Authentication Issues
- Ensure your Entra ID app has proper permissions granted
- Verify DefaultAzureCredential is working (use `az login` for local testing)

### SharePoint Not Found
- Verify Site ID and Drive ID are correct
- Ensure the user/app has read access to the library

### Blob Upload Fails
- Check blob storage connection string
- Ensure storage account has a `documents` container
- Verify storage account access policies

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

Next timer trigger will:
- Detect incomplete sync from previous attempt
- Resume processing remaining documents
- Skip already-processed documents
- Continue until completion or next failure

## Support

For issues or questions:
1. Check Azure Function App logs in Portal
2. Review Application Insights for detailed traces
3. Verify all configuration values are correct
4. See [RESTART_IMPLEMENTATION.md](RESTART_IMPLEMENTATION.md) for troubleshooting

## License

MIT
