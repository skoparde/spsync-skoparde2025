using System.Collections.Generic;
using System.Threading.Tasks;
using System.IO;
using System;

namespace SPSyncFunction
{
    public interface ISharePointService
    {
        Task<List<SharePointDocument>> GetDocumentsFromLibraryAsync(string siteId, string libraryId);
        Task<Stream> DownloadDocumentAsync(string driveId, string itemId);
    }

    public class SharePointDocument
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string WebUrl { get; set; }
        public DateTime CreatedDateTime { get; set; }
        public DateTime LastModifiedDateTime { get; set; }
        public long Size { get; set; }
        public string MimeType { get; set; }
        public Dictionary<string, object> Metadata { get; set; }
    }
}
