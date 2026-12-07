namespace Discovery.Domain.Models;

public sealed record ProductDatasheetSection(
    string Title,
    string Content);

public sealed record ProductFaqItem(
    string Question,
    string Answer);

public sealed record ProductCatalogItem(
    string Sku,
    string Name,
    string Category,
    string Brand,
    decimal Price,
    string Currency,
    int StockQuantity,
    string ShortSummary,
    IReadOnlyList<ProductDatasheetSection> DatasheetSections,
    IReadOnlyList<ProductFaqItem> Faqs,
    DateTimeOffset UpdatedAtUtc)
{
    public bool IsAvailable => StockQuantity > 0;
}

public sealed record ProductDocumentChunk(
    string ChunkId,
    string Sku,
    string ProductName,
    string Category,
    string SourceType,
    string SectionTitle,
    string Content,
    float[] Embedding,
    bool IsQuarantined = false,
    string? QuarantineReason = null);

public sealed record CatalogIngestionDocument(
    string Sku,
    string ProductName,
    string Category,
    string SourceType,
    string SectionTitle,
    string Content);

public sealed record QuarantinedChunkDetail(
    string ChunkId,
    string Sku,
    string SourceType,
    string Reason);

public sealed record IndexingReport(
    int TotalCatalogItems,
    int TotalChunksProcessed,
    int IndexedChunks,
    int QuarantinedChunks,
    IReadOnlyList<QuarantinedChunkDetail> QuarantinedDetails,
    string StorageBackend,
    string MetadataBackend,
    string EmbeddingProvider);
