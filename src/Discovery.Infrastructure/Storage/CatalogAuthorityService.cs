using System.Text.Json;
using Discovery.Domain.Abstractions;
using Discovery.Domain.Models;
using Discovery.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace Discovery.Infrastructure.Storage;

public sealed class CatalogAuthorityService : ICatalogAuthorityService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IReadOnlyList<ProductCatalogItem> _items;
    private readonly Dictionary<string, ProductCatalogItem> _bySku;

    public CatalogAuthorityService(IOptions<DiscoveryOptions> options)
        : this(LoadFromDisk(options.Value.CatalogFilePath))
    {
    }

    public CatalogAuthorityService(IReadOnlyList<ProductCatalogItem> items)
    {
        _items = items;
        _bySku = items.ToDictionary(static i => i.Sku, StringComparer.OrdinalIgnoreCase);
    }

    public Task<IReadOnlyList<ProductCatalogItem>> GetAllAsync(
        string? category = null,
        bool inStockOnly = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IEnumerable<ProductCatalogItem> query = _items;

        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(i => string.Equals(i.Category, category.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (inStockOnly)
        {
            query = query.Where(static i => i.StockQuantity > 0);
        }

        return Task.FromResult<IReadOnlyList<ProductCatalogItem>>(query.ToArray());
    }

    public Task<ProductCatalogItem?> GetBySkuAsync(string sku, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _bySku.TryGetValue(sku, out var item);
        return Task.FromResult(item);
    }

    private static IReadOnlyList<ProductCatalogItem> LoadFromDisk(string configuredPath)
    {
        var candidatePaths = new[]
        {
            configuredPath,
            Path.Combine(AppContext.BaseDirectory, configuredPath),
            Path.Combine(Directory.GetCurrentDirectory(), configuredPath),
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", configuredPath)),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", configuredPath))
        };

        var found = candidatePaths.FirstOrDefault(File.Exists);
        if (found is null)
        {
            return DefaultFallbackCatalog();
        }

        var json = File.ReadAllText(found);
        var items = JsonSerializer.Deserialize<List<ProductCatalogItem>>(json, JsonOptions);
        return items is { Count: > 0 } ? items : DefaultFallbackCatalog();
    }

    private static IReadOnlyList<ProductCatalogItem> DefaultFallbackCatalog() =>
    [
        new ProductCatalogItem(
            "LUM-MON-4K27",
            "Monitor Lumina Vision Pro 27\" 4K IPS",
            "Monitores",
            "Lumina",
            2899.90m,
            "BRL",
            14,
            "Monitor 4K UHD IPS de 27 polegadas com USB-C Power Delivery 96W e base ergonômica.",
            [
                new("Especificações Técnicas", "Painel IPS 27 polegadas, resolução 3840x2160 (4K UHD), 99% sRGB, brilho 400 nits, porta USB-C com Power Delivery de 96W, 2x HDMI 2.1, 1x DisplayPort 1.4 e hub USB-A integrado."),
                new("Ergonomia", "Base com ajuste de altura de 130mm, inclinação de -5° a +20°, rotação lateral e pivô de 90° para modo retrato, compatível com suporte VESA 100x100.")
            ],
            [
                new("O cabo USB-C carrega notebook enquanto transmite vídeo 4K?", "Sim, a porta USB-C transmite vídeo 4K a 60Hz, dados USB e fornece até 96W de energia pelo mesmo cabo.")
            ],
            DateTimeOffset.UtcNow)
    ];
}
