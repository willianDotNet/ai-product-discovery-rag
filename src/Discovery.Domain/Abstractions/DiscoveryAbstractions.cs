using Discovery.Domain.Evaluation;
using Discovery.Domain.Models;

namespace Discovery.Domain.Abstractions;

public interface ICatalogAuthorityService
{
    Task<IReadOnlyList<ProductCatalogItem>> GetAllAsync(
        string? category = null,
        bool inStockOnly = false,
        CancellationToken cancellationToken = default);

    Task<ProductCatalogItem?> GetBySkuAsync(
        string sku,
        CancellationToken cancellationToken = default);
}

public interface IDocumentStore
{
    string BackendName { get; }

    Task SaveCatalogDocumentsAsync(
        IReadOnlyList<ProductCatalogItem> items,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProductCatalogItem>> LoadCatalogDocumentsAsync(
        CancellationToken cancellationToken = default);
}

public interface IMetadataStore
{
    string BackendName { get; }

    Task SaveChunksAsync(
        IReadOnlyList<ProductDocumentChunk> chunks,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProductDocumentChunk>> GetChunksAsync(
        CancellationToken cancellationToken = default);

    Task ClearChunksAsync(CancellationToken cancellationToken = default);
}

public interface IRagDiscoveryService
{
    Task<IndexingReport> IndexCatalogAsync(
        IReadOnlyList<CatalogIngestionDocument>? additionalDocuments = null,
        string? embeddingProvider = null,
        CancellationToken cancellationToken = default);

    Task<DiscoveryResponse> DiscoverAsync(
        DiscoveryQuery query,
        CancellationToken cancellationToken = default);

    Task<EvaluationRunResult> RunEvaluationAsync(
        IReadOnlyList<string>? providers = null,
        int topK = 3,
        CancellationToken cancellationToken = default);
}
