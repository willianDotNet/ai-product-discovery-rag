using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Discovery.Infrastructure.Telemetry;

public static class DiscoveryTelemetry
{
    public const string ServiceName = "Discovery.Rag";

    public static readonly ActivitySource ActivitySource = new(ServiceName, "1.0.0");
    public static readonly Meter Meter = new(ServiceName, "1.0.0");

    public static readonly Histogram<double> RetrievalLatencyMs = Meter.CreateHistogram<double>(
        "discovery.retrieval.latency_ms",
        unit: "ms",
        description: "Latência da etapa de recuperação semântica (embeddings + similaridade).");

    public static readonly Histogram<double> GenerationLatencyMs = Meter.CreateHistogram<double>(
        "discovery.generation.latency_ms",
        unit: "ms",
        description: "Latência da geração grounded via Microsoft.Extensions.AI.");

    public static readonly Counter<long> InjectionBlocksCounter = Meter.CreateCounter<long>(
        "discovery.guardrail.injection_blocks",
        unit: "{blocks}",
        description: "Total de consultas ou chunks bloqueados por prompt injection.");

    public static readonly Counter<long> PiiRedactionsCounter = Meter.CreateCounter<long>(
        "discovery.guardrail.pii_redactions",
        unit: "{redactions}",
        description: "Total de consultas que passaram por redação de PII antes de chamar um provedor de IA.");

    public static readonly Counter<long> ProviderCallsCounter = Meter.CreateCounter<long>(
        "discovery.provider.calls",
        unit: "{calls}",
        description: "Total de chamadas a provedores de IA por provedor e modelo.");

    public static readonly Counter<long> QuarantinedChunksCounter = Meter.CreateCounter<long>(
        "discovery.chunks.quarantined",
        unit: "{chunks}",
        description: "Total de chunks de catálogo colocados em quarentena durante a indexação.");
}
