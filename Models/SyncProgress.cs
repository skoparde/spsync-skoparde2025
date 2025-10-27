using System;
using System.Collections.Generic;

namespace SPSyncFunction.Models
{
    /// <summary>
    /// Tracks the progress of a sync operation for restartability
    /// </summary>
    public class SyncProgress
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public DateTime StartTime { get; set; }
        public DateTime? LastUpdateTime { get; set; }
        public SyncStatus Status { get; set; }
        public int TotalDocuments { get; set; }
        public int ProcessedDocuments { get; set; }
        public int UploadedDocuments { get; set; }
        public int SkippedDocuments { get; set; }
        public int FailedDocuments { get; set; }
        public List<string> ProcessedDocumentIds { get; set; } = new List<string>();
        public List<FailedDocumentInfo> FailedDocuments_Info { get; set; } = new List<FailedDocumentInfo>();
        public string LastError { get; set; }
        public int RetryAttempt { get; set; }
        public DateTime? NextRetryTime { get; set; }
        public string SharePointSiteId { get; set; }
        public string SharePointDriveId { get; set; }

        public bool IsExpired(int timeoutMinutes = 120)
        {
            if (LastUpdateTime == null)
                return DateTime.UtcNow.Subtract(StartTime).TotalMinutes > timeoutMinutes;

            return DateTime.UtcNow.Subtract(LastUpdateTime.Value).TotalMinutes > timeoutMinutes;
        }
    }

    public enum SyncStatus
    {
        Pending,
        InProgress,
        Completed,
        Failed,
        PartiallyCompleted,
        Retrying
    }

    public class FailedDocumentInfo
    {
        public string DocumentId { get; set; }
        public string DocumentName { get; set; }
        public string ErrorMessage { get; set; }
        public DateTime FailedTime { get; set; }
        public int RetryCount { get; set; }
    }
}
