using SPSyncFunction.Models;
using System.Threading.Tasks;

namespace SPSyncFunction.Services
{
    /// <summary>
    /// Manages persistence of sync progress for restartability
    /// </summary>
    public interface ISyncProgressRepository
    {
        Task SaveProgressAsync(SyncProgress progress);
        Task<SyncProgress> GetLatestProgressAsync(string siteId, string driveId);
        Task DeleteProgressAsync(string progressId);
        Task<bool> HasInProgressSyncAsync(string siteId, string driveId);
    }
}
