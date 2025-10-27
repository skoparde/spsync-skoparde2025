using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace SPSyncFunction
{
    public interface IBlobStorageService
    {
        Task UploadDocumentAsync(Stream content, string fileName, Dictionary<string, string> metadata);
        Task<bool> DocumentExistsAsync(string fileName);
    }
}
