namespace SPSyncFunction.Models
{
    /// <summary>
    /// Represents a SharePoint site and drive combination to sync
    /// </summary>
    public class SiteConfiguration
    {
        public string SiteId { get; set; }
        public string DriveId { get; set; }
        public string BlobContainerName { get; set; } = "documents";
    }
}
