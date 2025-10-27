using System.Threading.Tasks;

namespace SPSyncFunction
{
    public interface IDocumentSyncService
    {
        Task SyncSharePointDocumentsAsync();
    }
}
