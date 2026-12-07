using Discovery.Domain.Abstractions;
using Discovery.Domain.Evaluation;
using Discovery.Domain.Security;
using Discovery.Infrastructure.AI;
using Discovery.Infrastructure.Options;
using Discovery.Infrastructure.Rag;
using Discovery.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Discovery.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDiscoveryInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<DiscoveryOptions>(configuration.GetSection(DiscoveryOptions.SectionName));
        var options = configuration.GetSection(DiscoveryOptions.SectionName).Get<DiscoveryOptions>() ?? new DiscoveryOptions();

        services.AddHttpClient("AiProvider", static client =>
        {
            client.Timeout = TimeSpan.FromSeconds(45);
        });

        services.AddSingleton<PromptInjectionGuard>();
        services.AddSingleton<PiiRedactor>();
        services.AddSingleton<RelevanceEvaluator>();
        services.AddSingleton<ICatalogAuthorityService, CatalogAuthorityService>();
        services.AddSingleton<IAiProviderFactory, AiProviderFactory>();

        if (!string.IsNullOrWhiteSpace(options.AzureStorageConnectionString))
        {
            services.AddSingleton<IDocumentStore, AzureBlobDocumentStore>();
        }
        else
        {
            services.AddSingleton<IDocumentStore, LocalDocumentStore>();
        }

        if (!string.IsNullOrWhiteSpace(options.CosmosConnectionString))
        {
            services.AddSingleton<IMetadataStore, CosmosMetadataStore>();
        }
        else
        {
            services.AddSingleton<IMetadataStore, InMemoryMetadataStore>();
        }

        services.AddSingleton<IRagDiscoveryService, RagDiscoveryService>();
        return services;
    }
}
