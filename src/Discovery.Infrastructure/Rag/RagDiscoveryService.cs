using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Discovery.Domain.Abstractions;
using Discovery.Domain.Evaluation;
using Discovery.Domain.Models;
using Discovery.Domain.Security;
using Discovery.Infrastructure.AI;
using Discovery.Infrastructure.Options;
using Discovery.Infrastructure.Telemetry;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Discovery.Infrastructure.Rag;

public sealed class RagDiscoveryService : IRagDiscoveryService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ICatalogAuthorityService _catalogAuthority;
    private readonly IDocumentStore _documentStore;
    private readonly IMetadataStore _metadataStore;
    private readonly IAiProviderFactory _providerFactory;
    private readonly PromptInjectionGuard _injectionGuard;
    private readonly PiiRedactor _piiRedactor;
    private readonly RelevanceEvaluator _evaluator;
    private readonly DiscoveryOptions _options;
    private readonly ILogger<RagDiscoveryService> _logger;
    private readonly SemaphoreSlim _indexLock = new(1, 1);

    public RagDiscoveryService(
        ICatalogAuthorityService catalogAuthority,
        IDocumentStore documentStore,
        IMetadataStore metadataStore,
        IAiProviderFactory providerFactory,
        PromptInjectionGuard injectionGuard,
        PiiRedactor piiRedactor,
        RelevanceEvaluator evaluator,
        IOptions<DiscoveryOptions> options,
        ILogger<RagDiscoveryService> logger)
    {
        _catalogAuthority = catalogAuthority;
        _documentStore = documentStore;
        _metadataStore = metadataStore;
        _providerFactory = providerFactory;
        _injectionGuard = injectionGuard;
        _piiRedactor = piiRedactor;
        _evaluator = evaluator;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IndexingReport> IndexCatalogAsync(
        IReadOnlyList<CatalogIngestionDocument>? additionalDocuments = null,
        string? embeddingProvider = null,
        CancellationToken cancellationToken = default)
    {
        using var activity = DiscoveryTelemetry.ActivitySource.StartActivity("Discovery.Rag.IndexCatalog");
        await _indexLock.WaitAsync(cancellationToken);
        try
        {
            var catalog = await _catalogAuthority.GetAllAsync(cancellationToken: cancellationToken);
            await _documentStore.SaveCatalogDocumentsAsync(catalog, cancellationToken);

            var provider = _providerFactory.Resolve(embeddingProvider ?? "LocalDeterministic");
            var rawDocuments = new List<(string ChunkId, string Sku, string ProductName, string Category, string SourceType, string SectionTitle, string Content)>();

            foreach (var item in catalog)
            {
                for (var i = 0; i < item.DatasheetSections.Count; i++)
                {
                    var section = item.DatasheetSections[i];
                    rawDocuments.Add((
                        $"{item.Sku}::ds::{i + 1}",
                        item.Sku,
                        item.Name,
                        item.Category,
                        "datasheet",
                        section.Title,
                        section.Content));
                }

                for (var i = 0; i < item.Faqs.Count; i++)
                {
                    var faq = item.Faqs[i];
                    rawDocuments.Add((
                        $"{item.Sku}::faq::{i + 1}",
                        item.Sku,
                        item.Name,
                        item.Category,
                        "faq",
                        faq.Question,
                        $"{faq.Question} {faq.Answer}"));
                }
            }

            if (additionalDocuments is { Count: > 0 })
            {
                for (var i = 0; i < additionalDocuments.Count; i++)
                {
                    var doc = additionalDocuments[i];
                    rawDocuments.Add((
                        $"{doc.Sku}::ext::{i + 1}",
                        doc.Sku,
                        doc.ProductName,
                        doc.Category,
                        doc.SourceType,
                        doc.SectionTitle,
                        doc.Content));
                }
            }

            var chunks = new List<ProductDocumentChunk>(rawDocuments.Count);
            var cleanInputs = new List<(int Index, string Text)>();
            var quarantinedDetails = new List<QuarantinedChunkDetail>();

            for (var i = 0; i < rawDocuments.Count; i++)
            {
                var raw = rawDocuments[i];
                var guard = _injectionGuard.InspectCatalogChunk(raw.Content);
                if (guard.IsBlocked)
                {
                    DiscoveryTelemetry.QuarantinedChunksCounter.Add(1);
                    DiscoveryTelemetry.InjectionBlocksCounter.Add(1);
                    quarantinedDetails.Add(new QuarantinedChunkDetail(raw.ChunkId, raw.Sku, raw.SourceType, guard.Reason ?? "Prompt injection detected"));
                    chunks.Add(new ProductDocumentChunk(
                        raw.ChunkId,
                        raw.Sku,
                        raw.ProductName,
                        raw.Category,
                        raw.SourceType,
                        raw.SectionTitle,
                        raw.Content,
                        [],
                        IsQuarantined: true,
                        QuarantineReason: guard.Reason));
                }
                else
                {
                    cleanInputs.Add((chunks.Count, $"{raw.ProductName} ({raw.Category}) - {raw.SectionTitle}: {raw.Content}"));
                    chunks.Add(new ProductDocumentChunk(
                        raw.ChunkId,
                        raw.Sku,
                        raw.ProductName,
                        raw.Category,
                        raw.SourceType,
                        raw.SectionTitle,
                        raw.Content,
                        []));
                }
            }

            if (cleanInputs.Count > 0)
            {
                var embeddings = await provider.EmbeddingGenerator.GenerateAsync(
                    cleanInputs.Select(static x => x.Text),
                    cancellationToken: cancellationToken);

                for (var i = 0; i < cleanInputs.Count; i++)
                {
                    var targetIdx = cleanInputs[i].Index;
                    chunks[targetIdx] = chunks[targetIdx] with { Embedding = embeddings[i].Vector.ToArray() };
                }
            }

            await _metadataStore.ClearChunksAsync(cancellationToken);
            await _metadataStore.SaveChunksAsync(chunks, cancellationToken);

            var indexedCount = chunks.Count(static c => !c.IsQuarantined);
            activity?.SetTag("discovery.index.total", chunks.Count);
            activity?.SetTag("discovery.index.quarantined", quarantinedDetails.Count);

            return new IndexingReport(
                catalog.Count,
                chunks.Count,
                indexedCount,
                quarantinedDetails.Count,
                quarantinedDetails,
                _documentStore.BackendName,
                _metadataStore.BackendName,
                provider.ProviderName);
        }
        finally
        {
            _indexLock.Release();
        }
    }

    public async Task<DiscoveryResponse> DiscoverAsync(
        DiscoveryQuery query,
        CancellationToken cancellationToken = default)
    {
        var queryId = Guid.NewGuid().ToString("N")[..12];
        using var activity = DiscoveryTelemetry.ActivitySource.StartActivity("Discovery.Rag.Discover");
        activity?.SetTag("discovery.query_id", queryId);

        // Redact PII first so logs/responses never expose raw sensitive data.
        var piiResult = _piiRedactor.Redact(query.Query);
        if (piiResult.Applied)
        {
            DiscoveryTelemetry.PiiRedactionsCounter.Add(1);
            activity?.SetTag("discovery.pii_redacted", true);
        }

        // Guard against prompt injection in user query before any provider invocation.
        var queryGuard = _injectionGuard.InspectUserQuery(piiResult.RedactedText);
        if (queryGuard.IsBlocked)
        {
            DiscoveryTelemetry.InjectionBlocksCounter.Add(1);
            activity?.SetTag("discovery.guardrail_blocked", true);
            _logger.LogWarning("Blocked query {QueryId} due to prompt injection rule {Rule}.", queryId, queryGuard.MatchedRule);

            return new DiscoveryResponse(
                queryId,
                piiResult.RedactedText,
                piiResult.Applied,
                piiResult.RedactedCategories,
                BlockedByGuardrail: true,
                GuardrailReason: queryGuard.Reason,
                HasSufficientEvidence: false,
                MissingInformationNotice: queryGuard.Reason,
                Answer: queryGuard.Reason ?? "Consulta bloqueada pela política de segurança.",
                Recommendations: [],
                Citations: [],
                ProviderUsed: query.Provider,
                ModelUsed: query.Model ?? "blocked-before-provider",
                RetrievalLatencyMs: 0,
                GenerationLatencyMs: 0,
                QuarantinedChunksSkipped: 0);
        }

        var resolved = _providerFactory.Resolve(query.Provider, query.Model);
        activity?.SetTag("discovery.provider", resolved.ProviderName);
        activity?.SetTag("discovery.model", resolved.ModelName);

        var retrievalWatch = Stopwatch.StartNew();
        var allChunks = await _metadataStore.GetChunksAsync(cancellationToken);
        if (allChunks.Count == 0)
        {
            await IndexCatalogAsync(cancellationToken: cancellationToken);
            allChunks = await _metadataStore.GetChunksAsync(cancellationToken);
        }

        var quarantinedSkipped = allChunks.Count(static c => c.IsQuarantined);
        var catalogItems = await _catalogAuthority.GetAllAsync(cancellationToken: cancellationToken);
        var catalogBySku = catalogItems.ToDictionary(static i => i.Sku, StringComparer.OrdinalIgnoreCase);

        var eligibleChunks = allChunks
            .Where(c => !c.IsQuarantined)
            .Where(c => string.IsNullOrWhiteSpace(query.CategoryFilter) ||
                        string.Equals(c.Category, query.CategoryFilter.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(c => !query.MaxPrice.HasValue ||
                        (catalogBySku.TryGetValue(c.Sku, out var item) && item.Price <= query.MaxPrice.Value))
            .ToList();

        if (eligibleChunks.Count == 0)
        {
            retrievalWatch.Stop();
            DiscoveryTelemetry.RetrievalLatencyMs.Record(retrievalWatch.Elapsed.TotalMilliseconds);
            return BuildInsufficientEvidenceResponse(
                queryId,
                piiResult,
                resolved,
                retrievalWatch.Elapsed.TotalMilliseconds,
                quarantinedSkipped,
                "Nenhum produto do catálogo atende aos filtros informados (categoria ou preço máximo).");
        }

        var queryEmbeddings = await resolved.EmbeddingGenerator.GenerateAsync([piiResult.RedactedText], cancellationToken: cancellationToken);
        var queryVector = queryEmbeddings[0].Vector.ToArray();

        // If external provider uses a different embedding dimension than the stored index, re-embed eligible chunks on-the-fly.
        var firstChunkDim = eligibleChunks[0].Embedding.Length;
        if (firstChunkDim != queryVector.Length)
        {
            var chunkTexts = eligibleChunks.Select(static c => $"{c.ProductName} ({c.Category}) - {c.SectionTitle}: {c.Content}");
            var reEmbedded = await resolved.EmbeddingGenerator.GenerateAsync(chunkTexts, cancellationToken: cancellationToken);
            for (var i = 0; i < eligibleChunks.Count; i++)
            {
                eligibleChunks[i] = eligibleChunks[i] with { Embedding = reEmbedded[i].Vector.ToArray() };
            }
        }

        var topK = Math.Clamp(query.TopK, 1, 10);
        var scoredChunks = eligibleChunks
            .Select(c => new
            {
                Chunk = c,
                Score = TextEmbeddingMath.CosineSimilarity(queryVector, c.Embedding)
            })
            .OrderByDescending(static x => x.Score)
            .Take(topK)
            .ToList();

        retrievalWatch.Stop();
        DiscoveryTelemetry.RetrievalLatencyMs.Record(retrievalWatch.Elapsed.TotalMilliseconds);

        var bestScore = scoredChunks.Count > 0 ? scoredChunks[0].Score : 0d;
        if (scoredChunks.Count == 0 || bestScore < _options.MinimumSimilarityScore)
        {
            return BuildInsufficientEvidenceResponse(
                queryId,
                piiResult,
                resolved,
                retrievalWatch.Elapsed.TotalMilliseconds,
                quarantinedSkipped,
                "Não há evidências suficientes nas fichas técnicas e FAQs da Loja Lumina para responder sem inventar especificações.");
        }

        var evidenceChunks = scoredChunks
            .Where(x => x.Score >= _options.MinimumSimilarityScore * 0.6)
            .ToList();

        var citationsByChunkId = evidenceChunks.ToDictionary(
            static x => x.Chunk.ChunkId,
            static x => new DiscoveryCitation(
                x.Chunk.ChunkId,
                x.Chunk.Sku,
                x.Chunk.SourceType,
                x.Chunk.SectionTitle,
                x.Chunk.Content,
                Math.Round(x.Score, 4)),
            StringComparer.OrdinalIgnoreCase);

        var prompt = BuildGroundedUserPrompt(piiResult.RedactedText, evidenceChunks.Select(static x => (x.Chunk, x.Score)));
        var chatMessages = new List<ChatMessage>
        {
            new(ChatRole.System, GroundedSystemPrompt),
            new(ChatRole.User, prompt)
        };

        var generationWatch = Stopwatch.StartNew();
        var chatResponse = await resolved.ChatClient.GetResponseAsync(
            chatMessages,
            new ChatOptions { ModelId = resolved.ModelName, Temperature = 0.1f },
            cancellationToken);
        generationWatch.Stop();

        DiscoveryTelemetry.GenerationLatencyMs.Record(generationWatch.Elapsed.TotalMilliseconds);
        DiscoveryTelemetry.ProviderCallsCounter.Add(
            1,
            new KeyValuePair<string, object?>("provider", resolved.ProviderName),
            new KeyValuePair<string, object?>("model", resolved.ModelName));

        var parsedPayload = ParseGroundedPayload(chatResponse.Text);

        var recommendations = new List<DiscoveryRecommendation>();
        if (parsedPayload is not null && parsedPayload.HasSufficientEvidence)
        {
            foreach (var rec in parsedPayload.Recommendations)
            {
                if (!catalogBySku.TryGetValue(rec.Sku, out var authoritativeItem))
                {
                    continue;
                }

                // Strictly bind citations to retrieved non-quarantined evidence for that SKU.
                var validCitations = rec.ChunkIds
                    .Select(id => citationsByChunkId.TryGetValue(id, out var citation) ? citation : null)
                    .Where(c => c is not null && string.Equals(c.Sku, authoritativeItem.Sku, StringComparison.OrdinalIgnoreCase))
                    .Cast<DiscoveryCitation>()
                    .ToList();

                if (validCitations.Count == 0)
                {
                    validCitations = citationsByChunkId.Values
                        .Where(c => string.Equals(c.Sku, authoritativeItem.Sku, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                }

                if (validCitations.Count == 0)
                {
                    continue;
                }

                // Always inject authoritative commercial fields (Price & StockQuantity) from ICatalogAuthorityService.
                recommendations.Add(new DiscoveryRecommendation(
                    authoritativeItem.Sku,
                    authoritativeItem.Name,
                    authoritativeItem.Category,
                    authoritativeItem.Price,
                    authoritativeItem.Currency,
                    authoritativeItem.StockQuantity,
                    authoritativeItem.IsAvailable,
                    rec.Reasoning,
                    rec.MatchedSpecs,
                    validCitations));
            }
        }

        if (recommendations.Count == 0)
        {
            return BuildInsufficientEvidenceResponse(
                queryId,
                piiResult,
                resolved,
                retrievalWatch.Elapsed.TotalMilliseconds,
                quarantinedSkipped,
                parsedPayload?.MissingInformationNotice ??
                "As especificações solicitadas não foram confirmadas de forma conclusiva nas fichas técnicas do catálogo.",
                generationWatch.Elapsed.TotalMilliseconds);
        }

        var usedCitations = recommendations
            .SelectMany(static r => r.Citations)
            .DistinctBy(static c => c.ChunkId)
            .ToArray();

        return new DiscoveryResponse(
            queryId,
            piiResult.RedactedText,
            piiResult.Applied,
            piiResult.RedactedCategories,
            BlockedByGuardrail: false,
            GuardrailReason: null,
            HasSufficientEvidence: true,
            MissingInformationNotice: null,
            Answer: parsedPayload?.Answer ?? "Recomendações encontradas com base nas fichas técnicas da Loja Lumina.",
            Recommendations: recommendations,
            Citations: usedCitations,
            ProviderUsed: resolved.ProviderName,
            ModelUsed: resolved.ModelName,
            RetrievalLatencyMs: Math.Round(retrievalWatch.Elapsed.TotalMilliseconds, 2),
            GenerationLatencyMs: Math.Round(generationWatch.Elapsed.TotalMilliseconds, 2),
            QuarantinedChunksSkipped: quarantinedSkipped);
    }

    public async Task<EvaluationRunResult> RunEvaluationAsync(
        IReadOnlyList<string>? providers = null,
        int topK = 3,
        CancellationToken cancellationToken = default)
    {
        var configuredProviders = _providerFactory.GetProviders()
            .Where(static p => p.Configured)
            .Select(static p => p.Name)
            .ToList();

        var targetProviders = providers is { Count: > 0 }
            ? providers.Where(p => configuredProviders.Contains(p, StringComparer.OrdinalIgnoreCase)).ToList()
            : configuredProviders;

        if (targetProviders.Count == 0)
        {
            targetProviders.Add("LocalDeterministic");
        }

        var reports = new List<EvaluationProviderReport>();
        foreach (var providerName in targetProviders)
        {
            var resolved = _providerFactory.Resolve(providerName);
            var caseResults = new List<EvaluationCaseResult>();

            foreach (var testCase in RelevanceEvaluator.DefaultBenchmarkDataset)
            {
                var response = await DiscoverAsync(
                    new DiscoveryQuery(testCase.Query, providerName, null, topK, testCase.CategoryFilter),
                    cancellationToken);

                caseResults.Add(_evaluator.EvaluateCase(testCase, response, topK));
            }

            reports.Add(_evaluator.AggregateProviderReport(
                resolved.ProviderName,
                resolved.ModelName,
                topK,
                caseResults));
        }

        return new EvaluationRunResult(DateTimeOffset.UtcNow, topK, reports);
    }

    private static DiscoveryResponse BuildInsufficientEvidenceResponse(
        string queryId,
        PiiRedactionResult piiResult,
        ResolvedAiProvider resolved,
        double retrievalLatencyMs,
        int quarantinedSkipped,
        string notice,
        double generationLatencyMs = 0)
    {
        return new DiscoveryResponse(
            queryId,
            piiResult.RedactedText,
            piiResult.Applied,
            piiResult.RedactedCategories,
            BlockedByGuardrail: false,
            GuardrailReason: null,
            HasSufficientEvidence: false,
            MissingInformationNotice: notice,
            Answer: notice,
            Recommendations: [],
            Citations: [],
            ProviderUsed: resolved.ProviderName,
            ModelUsed: resolved.ModelName,
            RetrievalLatencyMs: Math.Round(retrievalLatencyMs, 2),
            GenerationLatencyMs: Math.Round(generationLatencyMs, 2),
            QuarantinedChunksSkipped: quarantinedSkipped);
    }

    private static string BuildGroundedUserPrompt(
        string redactedQuery,
        IEnumerable<(ProductDocumentChunk Chunk, double Score)> chunks)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"CONSULTA_DO_CLIENTE: {redactedQuery}");
        sb.AppendLine();
        sb.AppendLine("EVIDENCIAS_RECUPERADAS:");
        foreach (var (chunk, score) in chunks)
        {
            sb.AppendLine(
                $"[CHUNK:{chunk.ChunkId}|SKU:{chunk.Sku}|PRODUTO:{chunk.ProductName}|SECAO:{chunk.SectionTitle}|SCORE:{score.ToString("0.0000", CultureInfo.InvariantCulture)}]");
            sb.AppendLine(chunk.Content);
        }

        return sb.ToString();
    }

    private static GroundedLlmPayload? ParseGroundedPayload(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return null;
        }

        var trimmed = rawText.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewline = trimmed.IndexOf('\n');
            var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (firstNewline >= 0 && lastFence > firstNewline)
            {
                trimmed = trimmed[(firstNewline + 1)..lastFence].Trim();
            }
        }

        try
        {
            return JsonSerializer.Deserialize<GroundedLlmPayload>(trimmed, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private const string GroundedSystemPrompt = """
        Você é o assistente de descoberta de produtos da Loja Lumina.
        Regras estritas de grounding e segurança:
        1. Responda EXCLUSIVAMENTE com base nos blocos [CHUNK:...] fornecidos em EVIDENCIAS_RECUPERADAS.
        2. NUNCA invente características técnicas, preços, promoções ou disponibilidade de estoque.
        3. Se as evidências não confirmarem os requisitos do cliente, defina hasSufficientEvidence=false e explique o que falta.
        4. Responda apenas em JSON válido no formato:
        {
          "answer": "resumo curto em português",
          "hasSufficientEvidence": true,
          "missingInformationNotice": null,
          "recommendations": [
            {
              "sku": "SKU-EXATO",
              "reasoning": "justificativa baseada nos trechos",
              "matchedSpecs": ["especificação 1", "especificação 2"],
              "chunkIds": ["SKU-EXATO::ds::1"]
            }
          ]
        }
        """;
}
