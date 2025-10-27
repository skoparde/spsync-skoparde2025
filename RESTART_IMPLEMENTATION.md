# SharePoint Sync - Restart Implementation Guide

This document describes the restartability features implemented to handle network issues, throttling, and other transient failures.

## Overview

The sync process is now resilient to transient failures and can automatically resume from checkpoints when errors occur. The implementation includes:

1. **Retry Policies** with exponential backoff
2. **Circuit Breaker** pattern for throttling
3. **Sync Progress Tracking** with checkpointing
4. **Automatic Recovery** from failure states

## Architecture

### Components

#### 1. RetryPolicy (Utilities/RetryPolicy.cs)
Implements exponential backoff retry logic with jitter to prevent thundering herd.

**Features:**
- Configurable max retries (default: 5)
- Exponential backoff with jitter
- Initial delay: 1000ms, Max delay: 60000ms
- Detects transient errors (timeouts, 503, 504)
- Special handling for throttling (HTTP 429)

**Usage:**
```csharp
await _retryPolicy.ExecuteAsync(async () => {
    // Operation that may fail transiently
    return await someAsyncOperation();
}, "OperationName");
```

**Transient Errors Detected:**
- HTTP 408 (Request Timeout)
- HTTP 503 (Service Unavailable)
- HTTP 504 (Gateway Timeout)
- HTTP 429 (Too Many Requests)
- OperationCanceledException
- Timeout errors

#### 2. CircuitBreaker (Utilities/CircuitBreaker.cs)
Prevents cascading failures when services are struggling.

**States:**
- **Closed**: Normal operation, requests pass through
- **Open**: Service failing, requests rejected with CircuitBreakerOpenException
- **Half-Open**: Testing recovery, limited requests allowed

**Configuration:**
- Failure threshold: 3 consecutive failures
- Success threshold: 2 successful operations to close circuit
- Timeout: 300 seconds (5 minutes) before transitioning to Half-Open

**Behavior:**
```
Closed -[3 failures]-> Open -[300s]-> Half-Open -[2 successes]-> Closed
                      |                             ^
                      |_____________[failure]_______|
```

#### 3. SyncProgress Model (Models/SyncProgress.cs)
Tracks the state of sync operations for resumability.

**Properties:**
```csharp
public class SyncProgress
{
    public string Id { get; set; }                          // Unique sync ID
    public DateTime StartTime { get; set; }                 // When sync started
    public DateTime? LastUpdateTime { get; set; }           // Last checkpoint time
    public SyncStatus Status { get; set; }                  // Current status
    public int TotalDocuments { get; set; }                 // Total docs to sync
    public int ProcessedDocuments { get; set; }             // Processed so far
    public int UploadedDocuments { get; set; }              // Successfully uploaded
    public int SkippedDocuments { get; set; }               // Already existed
    public int FailedDocuments { get; set; }                // Failed to sync
    public List<string> ProcessedDocumentIds { get; set; }  // Doc IDs processed
    public List<FailedDocumentInfo> FailedDocuments_Info { get; set; } // Failure details
    public string LastError { get; set; }                   // Last error message
    public int RetryAttempt { get; set; }                   // Current retry count
    public DateTime? NextRetryTime { get; set; }            // When to retry
}

public enum SyncStatus
{
    Pending,                // Queued
    InProgress,             // Currently syncing
    Completed,              // All docs processed successfully
    Failed,                 // Critical failure
    PartiallyCompleted,     // Some docs failed
    Retrying                // Recovering from failure
}
```

**Methods:**
- `IsExpired(int timeoutMinutes = 120)`: Check if progress record is stale

#### 4. ISyncProgressRepository (Services/ISyncProgressRepository.cs)
Interface for persisting sync progress.

**Implementation: BlobSyncProgressRepository**
- Stores progress as JSON in Azure Blob Storage
- Location: `sync-progress/{siteId}/{driveId}/progress.json`
- Survives function restarts
- Persists across Azure Function cold starts

**Methods:**
```csharp
Task SaveProgressAsync(SyncProgress progress)
Task<SyncProgress> GetLatestProgressAsync(string siteId, string driveId)
Task DeleteProgressAsync(string progressId)
Task<bool> HasInProgressSyncAsync(string siteId, string driveId)
```

## Sync Flow with Restartability

### Fresh Sync Start
```
Timer Trigger
    ↓
Check previous sync status
    ↓
Start new sync (Status = InProgress)
    ↓
Fetch document list from SharePoint
    ↓
Save progress checkpoint
    ↓
Process documents one-by-one:
    - Check if exists in blob (skip if true)
    - Download from SharePoint (with retry/circuit breaker)
    - Upload to blob storage
    - Save progress checkpoint
    ↓
Finalize (Status = Completed or PartiallyCompleted)
```

### Recovery from Failure
```
Timer Trigger (next hour)
    ↓
Check previous sync status
    ↓
Found Status = InProgress or Retrying (not expired)
    ↓
Resume from checkpoint:
    - Load processed document IDs
    - Fetch full document list again
    - Filter to unprocessed documents
    - Continue processing remaining docs
    ↓
Finalize (Status = Completed or PartiallyCompleted)
```

### Timeout & Expiry
```
Sync fails at T=0
    ↓
Progress saved with Status = Failed or Retrying
    ↓
Next trigger at T=1 hour:
    - Found progress record
    - IsExpired() returns false (< 120 min)
    - Resume sync
    ↓
If no activity for 2 hours:
    - IsExpired() returns true
    - Start fresh sync (prevents stale state)
```

## Retry Logic Details

### When Retries Trigger

**Individual Operation Level (RetryPolicy):**
- Document download from SharePoint fails transiently
- Blob upload fails with timeout
- Graph API returns 429 (throttling)

**Sync Level (DocumentSyncService):**
- Previous sync incomplete (Status = InProgress)
- Previous sync failed (Status = Failed)
- Progress record not expired (< 120 minutes old)

### Backoff Calculation
```
Attempt 1: 1000ms + jitter (0-100ms)     = 1000-1100ms
Attempt 2: 2000ms + jitter (0-200ms)     = 2000-2200ms
Attempt 3: 4000ms + jitter (0-400ms)     = 4000-4400ms
Attempt 4: 8000ms + jitter (0-800ms)     = 8000-8800ms
Attempt 5: 16000ms + jitter (0-1600ms)   = 16000-16600ms
Attempt 6: 32000ms + jitter (0-3200ms)   = 32000-35200ms (capped at 60000ms)

Total max wait: ~120 seconds for 5 retries
```

### Throttling Backoff
When HTTP 429 detected, backoff is doubled:
```
Attempt 1: 2000ms
Attempt 2: 4000ms
Attempt 3: 8000ms
Attempt 4: 16000ms
Attempt 5: 32000ms (capped at 60000ms)

Total max wait: ~120 seconds with more conservative spacing
```

## Configuration

### Environment Variables
Required in Azure Function App Settings:

```json
{
  "SHAREPOINT_SITE_ID": "contoso.sharepoint.com,12345,abcde",
  "SHAREPOINT_DRIVE_ID": "b12345abcde",
  "AzureWebJobsStorage": "DefaultEndpointsProtocol=https;..."
}
```

### Adjusting Retry Behavior

**In SharePointService Constructor:**
```csharp
_retryPolicy = new RetryPolicy(
    logger,
    maxRetries: 5,           // Change to retry more/less
    initialDelayMs: 1000,    // Starting delay
    maxDelayMs: 60000,       // Cap delay at 1 minute
    backoffMultiplier: 2.0   // Exponential growth factor
);

_circuitBreaker = new CircuitBreaker(
    logger,
    failureThreshold: 3,     // Trips after 3 failures
    successThreshold: 2,     // Closes after 2 successes
    timeoutSeconds: 300      // 5-minute timeout before half-open
);
```

### Adjusting Progress Expiry

**In ISyncProgressRepository.GetLatestProgressAsync():**
```csharp
// Default: 120 minutes (2 hours)
// Change: progress.IsExpired(timeoutMinutes: 240)
```

## Monitoring & Troubleshooting

### Key Logs

**Fresh Sync Start:**
```
"Starting SharePoint document sync..."
"Found {count} documents to sync"
```

**Recovery Detected:**
```
"Recovering from previous sync attempt (ID: {id})"
"Progress: {processed}/{total} documents processed"
"Resuming sync - Retry attempt {count}"
```

**Throttling Detected:**
```
"Throttling error in {operation} (attempt {n}/{max}): {error}"
"Backing off for {delay}ms..."
```

**Transient Error:**
```
"Transient error in {operation} (attempt {n}/{max}): {error}"
"Retrying in {delay}ms..."
```

**Final Status:**
```
"Sync completed - Status: {status}, Uploaded: {n}, Skipped: {n}, Failed: {n}"
```

### Progress State Tracking

View progress in Azure Portal:
1. Go to Storage Account → Blob Containers → documents
2. Browse folder: `sync-progress/{siteId}/{driveId}/progress.json`
3. Download and inspect JSON for current sync state

### Common Scenarios

**Scenario 1: Network timeout during document download**
```
1. SharePointService.DownloadDocumentAsync() fails with timeout
2. RetryPolicy detects transient error
3. Waits 1000ms, retries (up to 5 times)
4. If still fails after 5 attempts, logs error, moves to next document
5. Progress saved with failed document recorded
6. Next trigger resumes from checkpoint
```

**Scenario 2: Graph API throttling (HTTP 429)**
```
1. GetDocumentsFromLibraryAsync() gets 429 response
2. RetryPolicy detects throttling error (429)
3. Doubles backoff: 2000ms, 4000ms, 8000ms, 16000ms, 32000ms
4. Completes successfully on retry
5. Continues processing remaining documents
```

**Scenario 3: Function timeout (>10 minutes)**
```
1. Sync processing 1000 documents
2. Function runs out of time after processing 700
3. Current progress saved with Status = InProgress
4. Next hour's trigger detects incomplete sync
5. Resumes from document 701
6. Completes remaining 300 documents
```

**Scenario 4: Blob storage maintenance (temporary unavailable)**
```
1. Upload fails with 503 Service Unavailable
2. RetryPolicy retries with exponential backoff
3. Storage comes back online
4. Retry succeeds
5. Sync continues normally
```

## Recovery Guarantees

### What This Implementation Guarantees:
✅ Documents are not re-uploaded if already in blob storage
✅ Progress is persisted before moving to next document
✅ Failed documents are tracked and logged
✅ Sync can resume after arbitrary failures (network, service, function timeout)
✅ Transient errors are retried automatically
✅ Throttling is respected with exponential backoff

### What This Implementation Does NOT Guarantee:
❌ Every document will be synced in a single run (may take multiple hours for large libraries)
❌ Exactly-once semantics (same document could theoretically be processed twice if function instance crashes after upload but before checkpoint save)
❌ Order of document processing
❌ Sync will complete within specific timeframe

### Reducing Duplicate Risk:
To minimize risk of processing the same document twice:
1. Progress is saved immediately after upload (before disposal)
2. Blob storage UploadAsync with overwrite: true is idempotent
3. Failed document list prevents retry of known failures

## Testing Restartability

### Manual Testing Steps

**1. Simulate Network Failure:**
```csharp
// In SharePointService, temporarily add:
if (documentCount % 5 == 0)
    throw new HttpRequestException("Simulated timeout", null, HttpStatusCode.RequestTimeout);
```

**2. Monitor Recovery:**
```bash
# Watch function logs
func azure functionapp logstream <function-app-name>

# Look for patterns:
# - "Recovering from previous sync"
# - "Retry attempt X of Y"
# - Final sync status
```

**3. Verify Progress Persistence:**
```bash
# List blob storage contents
az storage blob list \
  --container-name documents \
  --account-name <storage-account> \
  --output table

# Should see: sync-progress/{siteId}/{driveId}/progress.json
```

## Performance Considerations

### Memory Usage
- Progress object: ~1-5 KB per sync
- Processed IDs list: ~50 bytes per document
- For 10,000 documents: ~500 KB in memory

### Storage Costs
- Progress file: ~1-5 KB per sync
- Updated hourly: ~730 KB/year per library
- Negligible cost

### Retry Delays
- In ideal case: 0ms (no retries)
- With 1 transient error: +1000ms
- With throttling: +6-60 seconds per document
- With multiple failures: Up to 2+ minutes delay total

### Circuit Breaker Impact
- When open: Fail-fast (no additional delay)
- When half-open: Allow limited requests (faster recovery detection)
- Prevents wasting retry attempts during service outages

## Best Practices

1. **Monitor Failed Documents:**
   - Check sync logs for `Failed to sync document`
   - Investigate why specific documents fail
   - Some documents may require investigation (permissions, corruption)

2. **Adjust Retry Thresholds:**
   - Increase maxRetries for unreliable networks
   - Decrease for faster fail-over to next document
   - Balance between resilience and performance

3. **Monitor Circuit Breaker:**
   - Watch for "Circuit breaker is now OPEN"
   - Indicates SharePoint or Blob Storage is unhealthy
   - May indicate need to scale up services

4. **Check Progress Files:**
   - Regularly clean up old completed progress files
   - Monitor for stuck "InProgress" status
   - Investigate if expiry timeout is too long

5. **Alert on Failures:**
   - Set up Application Insights alerts for "Status: Failed"
   - Monitor retry attempt counts
   - Alert if FailedDocuments grows unexpectedly

## References

- [Retry patterns](https://docs.microsoft.com/en-us/azure/architecture/patterns/retry)
- [Circuit breaker pattern](https://docs.microsoft.com/en-us/azure/architecture/patterns/circuit-breaker)
- [Exponential backoff](https://en.wikipedia.org/wiki/Exponential_backoff)
- [Azure Functions timeout](https://docs.microsoft.com/en-us/azure/azure-functions/functions-host-json#functiontimeout)
