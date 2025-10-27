using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Graph;
using SPSyncFunction.Services;
using System;
using SPSyncFunction;
var host = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .ConfigureServices(services =>
    {
        // Add Azure Blob Storage client
        services.AddSingleton(sp =>
        {
            var storageConnectionString = Environment.GetEnvironmentVariable("AzureWebJobsStorage")
                ?? throw new InvalidOperationException("AzureWebJobsStorage is not configured");
            return new BlobContainerClient(
                new Uri($"{storageConnectionString.Split(';')[1].Split('=')[1]}/documents"),
                new DefaultAzureCredential());
        });

        // Add Microsoft Graph client
        services.AddSingleton(sp =>
        {
            var credentials = new DefaultAzureCredential();
            var graphClient = new GraphServiceClient(credentials);
            return graphClient;
        });

        // Add custom services
        services.AddScoped<IConfigurationService, ConfigurationService>();
        services.AddScoped<ISharePointService, SharePointService>();
        services.AddScoped<IBlobStorageService, BlobStorageService>();
        services.AddScoped<ISyncProgressRepository, BlobSyncProgressRepository>();
        services.AddScoped<IDocumentSyncService, DocumentSyncService>();
    })
    .Build();

host.Run();
