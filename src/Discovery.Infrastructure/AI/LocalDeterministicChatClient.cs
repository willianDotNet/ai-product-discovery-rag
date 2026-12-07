using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace Discovery.Infrastructure.AI;

public sealed record GroundedLlmRecommendation(
    string Sku,
    string Reasoning,
    IReadOnlyList<string> MatchedSpecs,
    IReadOnlyList<string> ChunkIds);

public sealed record GroundedLlmPayload(
    string Answer,
    bool HasSufficientEvidence,
    string? MissingInformationNotice,
    IReadOnlyList<GroundedLlmRecommendation> Recommendations);

public sealed partial class LocalDeterministicChatClient : IChatClient
{
    public ChatClientMetadata Metadata { get; } =
        new("LocalDeterministic", new Uri("local://deterministic-chat"), "lumina-grounded-extractive-v1");

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var userMessage = messages.LastOrDefault(static m => m.Role == ChatRole.User)?.Text ?? string.Empty;
        var parsedQuery = ExtractQuery(userMessage);
        var queryTokens = TextEmbeddingMath.Tokenize(parsedQuery).ToHashSet(StringComparer.Ordinal);
        var chunks = ParseEvidenceChunks(userMessage);

        if (chunks.Count == 0)
        {
            var emptyPayload = new GroundedLlmPayload(
                "Não encontrei evidências suficientes nas fichas técnicas e FAQs da Loja Lumina para responder com segurança.",
                false,
                "Nenhum trecho compatível foi encontrado no catálogo indexado.",
                []);

            return Task.FromResult(BuildResponse(emptyPayload));
        }

        var groupedBySku = chunks
            .GroupBy(static c => c.Sku, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var allContent = string.Join(" ", group.Select(static g => g.Content));
                var chunkTokens = TextEmbeddingMath.Tokenize(allContent).ToHashSet(StringComparer.Ordinal);
                var overlap = queryTokens.Count(chunkTokens.Contains);
                var bestScore = group.Max(static g => g.Score);
                return new
                {
                    Sku = group.Key,
                    ProductName = group.First().ProductName,
                    Score = bestScore + overlap * 0.05,
                    Overlap = overlap,
                    Chunks = group.ToList()
                };
            })
            .OrderByDescending(static g => g.Score)
            .ToList();

        var recommendations = new List<GroundedLlmRecommendation>();
        var summaryBuilder = new StringBuilder();
        summaryBuilder.Append("Com base exclusivamente nas fichas técnicas e FAQs da Loja Lumina, encontrei ");
        summaryBuilder.Append(groupedBySku.Count == 1 ? "o seguinte item compatível:" : "os seguintes itens compatíveis:");

        foreach (var item in groupedBySku.Take(3))
        {
            var specs = ExtractMatchedSentences(item.Chunks, queryTokens);
            var chunkIds = item.Chunks.Select(static c => c.ChunkId).Distinct(StringComparer.Ordinal).ToArray();
            var reasoning = specs.Count > 0
                ? $"Evidenciado na documentação técnica ({string.Join(", ", item.Chunks.Select(c => c.SectionTitle).Distinct())}): {string.Join(" ", specs)}"
                : $"Relacionado diretamente aos trechos recuperados em {string.Join(", ", item.Chunks.Select(c => c.SectionTitle).Distinct())}.";

            recommendations.Add(new GroundedLlmRecommendation(
                item.Sku,
                reasoning,
                specs,
                chunkIds));

            summaryBuilder.Append($" {item.ProductName} ({item.Sku})");
        }

        summaryBuilder.Append(". Preços e estoque exibidos seguem a API autoritativa de catálogo.");

        var payload = new GroundedLlmPayload(
            summaryBuilder.ToString(),
            true,
            null,
            recommendations);

        return Task.FromResult(BuildResponse(payload));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, response.Text);
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceType == typeof(ChatClientMetadata) ? Metadata : null;

    public void Dispose()
    {
    }

    private static ChatResponse BuildResponse(GroundedLlmPayload payload)
    {
        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, json))
        {
            ModelId = "lumina-grounded-extractive-v1"
        };
    }

    private static string ExtractQuery(string prompt)
    {
        var marker = "CONSULTA_DO_CLIENTE:";
        var idx = prompt.IndexOf(marker, StringComparison.Ordinal);
        if (idx < 0)
        {
            return prompt;
        }

        var after = prompt[(idx + marker.Length)..];
        var endIdx = after.IndexOf("EVIDENCIAS_RECUPERADAS:", StringComparison.Ordinal);
        return (endIdx >= 0 ? after[..endIdx] : after).Trim();
    }

    private static List<ParsedChunk> ParseEvidenceChunks(string prompt)
    {
        var results = new List<ParsedChunk>();
        foreach (Match match in ChunkBlockRegex().Matches(prompt))
        {
            var chunkId = match.Groups["id"].Value.Trim();
            var sku = match.Groups["sku"].Value.Trim();
            var product = match.Groups["product"].Value.Trim();
            var section = match.Groups["section"].Value.Trim();
            var scoreText = match.Groups["score"].Value.Trim();
            var content = match.Groups["content"].Value.Trim();
            _ = double.TryParse(scoreText, System.Globalization.CultureInfo.InvariantCulture, out var score);

            results.Add(new ParsedChunk(chunkId, sku, product, section, score, content));
        }

        return results;
    }

    private static IReadOnlyList<string> ExtractMatchedSentences(
        IReadOnlyList<ParsedChunk> chunks,
        HashSet<string> queryTokens)
    {
        var sentences = chunks
            .SelectMany(static c => c.Content.Split(['.', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(static s => s.Length >= 8)
            .Select(s =>
            {
                var tokens = TextEmbeddingMath.Tokenize(s);
                var matches = tokens.Count(queryTokens.Contains);
                return new { Sentence = s, Matches = matches };
            })
            .OrderByDescending(static x => x.Matches)
            .Take(2)
            .Select(static x => x.Sentence)
            .ToArray();

        return sentences;
    }

    private sealed record ParsedChunk(
        string ChunkId,
        string Sku,
        string ProductName,
        string SectionTitle,
        double Score,
        string Content);

    [GeneratedRegex(
        @"\[CHUNK:(?<id>[^\]]+)\|SKU:(?<sku>[^\|]+)\|PRODUTO:(?<product>[^\|]+)\|SECAO:(?<section>[^\|]+)\|SCORE:(?<score>[^\]]+)\]\s*(?<content>.*?)(?=\n\[CHUNK:|\z)",
        RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex ChunkBlockRegex();
}
