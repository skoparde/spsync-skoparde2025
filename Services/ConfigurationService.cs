using Microsoft.Extensions.Logging;
using SPSyncFunction.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace SPSyncFunction.Services
{
    /// <summary>
    /// Loads site configurations from environment variables or JSON configuration
    /// Supports multiple sites and drives
    /// </summary>
    public class ConfigurationService : IConfigurationService
    {
        private readonly ILogger<ConfigurationService> _logger;

        public ConfigurationService(ILogger<ConfigurationService> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// Loads site configurations from environment variables
        /// Supports two formats:
        /// 1. JSON format: SHAREPOINT_SITES_CONFIG='[{"SiteId":"...", "DriveId":"...", "BlobContainerName":"..."}]'
        /// 2. Pipe-separated format: SHAREPOINT_SITES='siteId|driveId|container;...'
        /// </summary>
        public Task<List<SiteConfiguration>> GetSiteConfigurationsAsync()
        {
            try
            {
                // First, try to load from JSON configuration
                var jsonConfig = Environment.GetEnvironmentVariable("SHAREPOINT_SITES_CONFIG");
                if (!string.IsNullOrWhiteSpace(jsonConfig))
                {
                    _logger.LogInformation("Loading site configurations from JSON");
                    var configs = JsonSerializer.Deserialize<List<SiteConfiguration>>(jsonConfig);

                    if (configs != null && configs.Any())
                    {
                        ValidateConfigurations(configs);
                        _logger.LogInformation($"Loaded {configs.Count} site configurations from JSON");
                        return Task.FromResult(configs);
                    }
                }

                // Fallback: Try to load individual sites from pipe-separated environment variables
                var sitesJson = Environment.GetEnvironmentVariable("SHAREPOINT_SITES");
                if (!string.IsNullOrWhiteSpace(sitesJson))
                {
                    _logger.LogInformation("Loading site configurations from pipe-separated format");
                    var configs = ParsePipeSeparatedConfigs(sitesJson);

                    if (configs.Any())
                    {
                        ValidateConfigurations(configs);
                        _logger.LogInformation($"Loaded {configs.Count} site configurations from pipe-separated format");
                        return Task.FromResult(configs);
                    }
                }

                throw new InvalidOperationException(
                    "No site configurations found. Configure using either: " +
                    "1. SHAREPOINT_SITES_CONFIG with JSON array, or " +
                    "2. SHAREPOINT_SITES with pipe-separated format (SiteId|DriveId|ContainerName;...)");
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error loading site configurations: {ex.Message}", ex);
                throw;
            }
        }

        /// <summary>
        /// Parses pipe-separated configuration format
        /// Example: "siteId1|driveId1|container1;siteId2|driveId2|container2"
        /// </summary>
        private List<SiteConfiguration> ParsePipeSeparatedConfigs(string sitesJson)
        {
            var configs = new List<SiteConfiguration>();
            var sites = sitesJson.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var site in sites)
            {
                var parts = site.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length < 2)
                {
                    _logger.LogWarning($"Invalid site configuration format: {site}. Expected SiteId|DriveId[|ContainerName]");
                    continue;
                }

                configs.Add(new SiteConfiguration
                {
                    SiteId = parts[0].Trim(),
                    DriveId = parts[1].Trim(),
                    BlobContainerName = parts.Length > 2 ? parts[2].Trim() : "documents"
                });
            }

            return configs;
        }

        /// <summary>
        /// Validates that all configurations have required fields
        /// </summary>
        private void ValidateConfigurations(List<SiteConfiguration> configs)
        {
            foreach (var config in configs)
            {
                if (string.IsNullOrWhiteSpace(config.SiteId))
                    throw new InvalidOperationException("SiteId is required in configuration");
                if (string.IsNullOrWhiteSpace(config.DriveId))
                    throw new InvalidOperationException("DriveId is required in configuration");
                if (string.IsNullOrWhiteSpace(config.BlobContainerName))
                    config.BlobContainerName = "documents";
            }
        }
    }
}
