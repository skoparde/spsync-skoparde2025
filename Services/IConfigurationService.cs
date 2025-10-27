using SPSyncFunction.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SPSyncFunction.Services
{
    /// <summary>
    /// Manages loading site configurations for multi-site sync
    /// </summary>
    public interface IConfigurationService
    {
        Task<List<SiteConfiguration>> GetSiteConfigurationsAsync();
    }
}
