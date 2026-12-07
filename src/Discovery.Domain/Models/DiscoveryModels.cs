namespace Discovery.Domain.Models;

public sealed record DiscoveryQuery(
    string Query,
    string Provider = "LocalDeterministic",
    string? Model = null,
    int TopK = 4,
    string? CategoryFilter = null,
    decimal? MaxPrice = null);

public sealed record DiscoveryCitation(
    string ChunkId,
    string Sku,
    string SourceType,
    string SectionTitle,
    string Excerpt,
    double SimilarityScore);

public sealed record DiscoveryRecommendation(
    string Sku,
    string ProductName,
    string Category,
    decimal AuthoritativePrice,
    string Currency,
    int AuthoritativeStockQuantity,
    bool InStock,
    string Reasoning,
    IReadOnlyList<string> MatchedSpecs,
    IReadOnlyList<DiscoveryCitation> Citations);

public sealed record DiscoveryResponse(
    string QueryId,
    string RedactedQuery,
    bool PiiRedactionApplied,
    IReadOnlyList<string> PiiEntitiesRedacted,
    bool BlockedByGuardrail,
    string? GuardrailReason,
    bool HasSufficientEvidence,
    string? MissingInformationNotice,
    string Answer,
    IReadOnlyList<DiscoveryRecommendation> Recommendations,
    IReadOnlyList<DiscoveryCitation> Citations,
    string ProviderUsed,
    string ModelUsed,
    double RetrievalLatencyMs,
    double GenerationLatencyMs,
    int QuarantinedChunksSkipped);

public sealed record ProviderDescriptor(
    string Name,
    string DisplayName,
    string DefaultModel,
    bool Configured,
    bool RequiresApiKey,
    bool SupportsEmbeddings,
    string Notes);
