using SPSyncFunction.Models;
using System.Threading.Tasks;

namespace SPSyncFunction
{
    public interface IDocumentSyncService
    {
        Task SyncSharePointDocumentsAsync(SiteConfiguration siteConfig);
    }
}
