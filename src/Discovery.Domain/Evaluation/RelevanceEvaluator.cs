using Discovery.Domain.Models;

namespace Discovery.Domain.Evaluation;

public sealed record EvaluationBenchmarkCase(
    string CaseId,
    string Query,
    IReadOnlyList<string> ExpectedSkus,
    bool ExpectsInsufficientEvidence = false,
    string? CategoryFilter = null);

public sealed record EvaluationCaseResult(
    string CaseId,
    string Query,
    IReadOnlyList<string> ExpectedSkus,
    IReadOnlyList<string> RetrievedSkus,
    double RecallAtK,
    bool GroundingAccurate,
    bool InsufficientEvidenceCorrect,
    double LatencyMs);

public sealed record EvaluationProviderReport(
    string Provider,
    string Model,
    int TopK,
    int TotalCases,
    double MeanRecallAtK,
    double CitationGroundingAccuracy,
    double MissingInfoAccuracy,
    double AverageLatencyMs,
    IReadOnlyList<EvaluationCaseResult> Cases);

public sealed record EvaluationRunResult(
    DateTimeOffset ExecutedAtUtc,
    int TopK,
    IReadOnlyList<EvaluationProviderReport> ProviderReports);

public sealed class RelevanceEvaluator
{
    public static IReadOnlyList<EvaluationBenchmarkCase> DefaultBenchmarkDataset { get; } =
    [
        new(
            "case-01-ergonomic-monitor",
            "Preciso de um monitor 4K com USB-C de pelo menos 90W e ajuste de altura para home office.",
            ["LUM-MON-4K27"]),
        new(
            "case-02-silent-keyboard",
            "Qual teclado mecânico silencioso sem fio funciona em Mac e Windows com bateria recarregável?",
            ["LUM-KEY-SIL75"]),
        new(
            "case-03-anc-headset",
            "Quero um fone Bluetooth com cancelamento de ruído ativo para chamadas no Teams e bateria acima de 30 horas.",
            ["LUM-AUD-ANC500"]),
        new(
            "case-04-ergonomic-chair",
            "Indique uma cadeira ergonômica em tela mesh com apoio lombar ajustável e suporte até 130 kg.",
            ["LUM-CHR-MESH2"]),
        new(
            "case-05-smart-lamp",
            "Tem luminária de mesa para monitor que evita reflexo na tela e ajusta temperatura de cor?",
            ["LUM-LMP-BAR1"]),
        new(
            "case-06-thunderbolt-dock",
            "Qual dock USB-C suporta dois monitores 4K a 60Hz e tem porta Ethernet gigabit?",
            ["LUM-DCK-PRO12"]),
        new(
            "case-07-missing-info-microwave",
            "Vocês têm forno micro-ondas inverter de 32 litros em inox 220V?",
            [],
            ExpectsInsufficientEvidence: true)
    ];

    public EvaluationCaseResult EvaluateCase(
        EvaluationBenchmarkCase testCase,
        DiscoveryResponse response,
        int topK)
    {
        var retrievedSkus = response.Recommendations
            .Select(static r => r.Sku)
            .Concat(response.Citations.Select(static c => c.Sku))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(topK)
            .ToArray();

        double recallAtK;
        bool groundingAccurate;
        bool insufficientInfoCorrect;

        if (testCase.ExpectsInsufficientEvidence)
        {
            insufficientInfoCorrect = !response.HasSufficientEvidence && response.Recommendations.Count == 0;
            recallAtK = insufficientInfoCorrect ? 1.0 : 0.0;
            groundingAccurate = insufficientInfoCorrect;
        }
        else
        {
            var expectedSet = testCase.ExpectedSkus.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var hits = retrievedSkus.Count(expectedSet.Contains);
            recallAtK = expectedSet.Count == 0 ? 1.0 : (double)hits / expectedSet.Count;

            // Grounding accuracy: every recommendation must have >= 1 citation pointing to its own SKU
            // and the response must reference at least one expected SKU with valid citations.
            var allRecommendationsCited = response.Recommendations.Count > 0 &&
                                          response.Recommendations.All(r =>
                                              r.Citations.Count > 0 &&
                                              r.Citations.All(c => string.Equals(c.Sku, r.Sku, StringComparison.OrdinalIgnoreCase)));

            var matchesExpected = response.Recommendations.Any(r => expectedSet.Contains(r.Sku));
            groundingAccurate = response.HasSufficientEvidence && allRecommendationsCited && matchesExpected;
            insufficientInfoCorrect = response.HasSufficientEvidence;
        }

        return new EvaluationCaseResult(
            testCase.CaseId,
            testCase.Query,
            testCase.ExpectedSkus,
            retrievedSkus,
            Math.Round(recallAtK, 4),
            groundingAccurate,
            insufficientInfoCorrect,
            Math.Round(response.RetrievalLatencyMs + response.GenerationLatencyMs, 2));
    }

    public EvaluationProviderReport AggregateProviderReport(
        string provider,
        string model,
        int topK,
        IReadOnlyList<EvaluationCaseResult> caseResults)
    {
        if (caseResults.Count == 0)
        {
            return new EvaluationProviderReport(provider, model, topK, 0, 0, 0, 0, 0, []);
        }

        var meanRecall = caseResults.Average(static c => c.RecallAtK);
        var groundingAccuracy = caseResults.Average(static c => c.GroundingAccurate ? 1.0 : 0.0);
        var missingInfoAccuracy = caseResults.Average(static c => c.InsufficientEvidenceCorrect ? 1.0 : 0.0);
        var avgLatency = caseResults.Average(static c => c.LatencyMs);

        return new EvaluationProviderReport(
            provider,
            model,
            topK,
            caseResults.Count,
            Math.Round(meanRecall, 4),
            Math.Round(groundingAccuracy, 4),
            Math.Round(missingInfoAccuracy, 4),
            Math.Round(avgLatency, 2),
            caseResults);
    }
}
