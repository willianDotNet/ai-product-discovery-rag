using System.Net;
using System.Net.Http.Json;
using Discovery.Domain.Evaluation;
using Discovery.Domain.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Discovery.Tests;

public sealed class DiscoveryApiIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public DiscoveryApiIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task HealthAndCatalogEndpoints_ShouldReturnOk()
    {
        var healthRes = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, healthRes.StatusCode);

        var catalog = await _client.GetFromJsonAsync<List<ProductCatalogItem>>("/api/catalog");
        Assert.NotNull(catalog);
        Assert.True(catalog.Count >= 6);
    }

    [Fact]
    public async Task DiscoveryAskAndEvaluationEndpoints_ShouldWorkEndToEnd()
    {
        var indexRes = await _client.PostAsJsonAsync("/api/documents/index", new { });
        Assert.Equal(HttpStatusCode.OK, indexRes.StatusCode);

        var askRes = await _client.PostAsJsonAsync("/api/discovery/ask", new DiscoveryQuery(
            "Quero um fone Bluetooth com cancelamento de ruído ativo para Teams e bateria acima de 30 horas.",
            Provider: "LocalDeterministic"));
        Assert.Equal(HttpStatusCode.OK, askRes.StatusCode);

        var discovery = await askRes.Content.ReadFromJsonAsync<DiscoveryResponse>();
        Assert.NotNull(discovery);
        Assert.True(discovery.HasSufficientEvidence);
        Assert.Contains(discovery.Recommendations, r => r.Sku == "LUM-AUD-ANC500");

        var evalRes = await _client.PostAsJsonAsync("/api/evaluation/run", new { topK = 3 });
        Assert.Equal(HttpStatusCode.OK, evalRes.StatusCode);

        var eval = await evalRes.Content.ReadFromJsonAsync<EvaluationRunResult>();
        Assert.NotNull(eval);
        Assert.NotEmpty(eval.ProviderReports);
    }
}
