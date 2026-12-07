using Discovery.Domain.Abstractions;
using Discovery.Domain.Models;
using Discovery.Infrastructure;
using Discovery.Infrastructure.AI;
using Discovery.Infrastructure.Telemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDiscoveryInfrastructure(builder.Configuration);

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader());
});

var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
var enableConsoleOtel = builder.Configuration.GetValue<bool>("Discovery:EnableConsoleTelemetry");

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(DiscoveryTelemetry.ServiceName, serviceVersion: "1.0.0"))
    .WithTracing(tracing =>
    {
        tracing
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddSource(DiscoveryTelemetry.ServiceName);

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
            tracing.AddOtlpExporter();
        }
        else if (enableConsoleOtel)
        {
            tracing.AddConsoleExporter();
        }
    })
    .WithMetrics(metrics =>
    {
        metrics
            .AddAspNetCoreInstrumentation()
            .AddMeter(DiscoveryTelemetry.ServiceName);

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
            metrics.AddOtlpExporter();
        }
        else if (enableConsoleOtel)
        {
            metrics.AddConsoleExporter();
        }
    });

var app = builder.Build();

app.UseCors();

app.MapGet("/health", async (
    ICatalogAuthorityService catalog,
    IDocumentStore docStore,
    IMetadataStore metadataStore,
    CancellationToken ct) =>
{
    var items = await catalog.GetAllAsync(cancellationToken: ct);
    return Results.Ok(new
    {
        status = "healthy",
        service = "ai-product-discovery-rag",
        store = "Loja Lumina",
        documentStore = docStore.BackendName,
        metadataStore = metadataStore.BackendName,
        catalogItems = items.Count,
        timestampUtc = DateTimeOffset.UtcNow
    });
});

app.MapGet("/api/catalog", async (
    string? category,
    bool? inStockOnly,
    ICatalogAuthorityService catalog,
    CancellationToken ct) =>
{
    var items = await catalog.GetAllAsync(category, inStockOnly ?? false, ct);
    return Results.Ok(items);
});

app.MapGet("/api/providers", (IAiProviderFactory providerFactory) =>
    Results.Ok(providerFactory.GetProviders()));

app.MapPost("/api/documents/index", async (
    IndexDocumentsRequest? request,
    IRagDiscoveryService discoveryService,
    CancellationToken ct) =>
{
    try
    {
        var report = await discoveryService.IndexCatalogAsync(
            request?.Documents,
            request?.EmbeddingProvider,
            ct);
        return Results.Ok(report);
    }
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/api/discovery/ask", async (
    DiscoveryQuery query,
    IRagDiscoveryService discoveryService,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(query.Query))
    {
        return Results.BadRequest(new { error = "O campo 'query' é obrigatório." });
    }

    try
    {
        var response = await discoveryService.DiscoverAsync(query, ct);
        return Results.Ok(response);
    }
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/api/evaluation/run", async (
    RunEvaluationRequest? request,
    IRagDiscoveryService discoveryService,
    CancellationToken ct) =>
{
    try
    {
        var topK = Math.Clamp(request?.TopK ?? 3, 1, 10);
        var result = await discoveryService.RunEvaluationAsync(request?.Providers, topK, ct);
        return Results.Ok(result);
    }
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.Run();

public sealed record IndexDocumentsRequest(
    IReadOnlyList<CatalogIngestionDocument>? Documents = null,
    string? EmbeddingProvider = null);

public sealed record RunEvaluationRequest(
    IReadOnlyList<string>? Providers = null,
    int? TopK = 3);

public partial class Program;
