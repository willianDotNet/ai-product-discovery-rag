using System.Text;
using System.Text.Json;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Discovery.Domain.Abstractions;
using Discovery.Domain.Models;
using Discovery.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace Discovery.Infrastructure.Storage;

public sealed class LocalDocumentStore : IDocumentStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string _directoryPath;

    public LocalDocumentStore(IOptions<DiscoveryOptions> options)
    {
        _directoryPath = options.Value.LocalDocumentStorePath;
    }

    public string BackendName => "LocalDocumentStore";

    public async Task SaveCatalogDocumentsAsync(
        IReadOnlyList<ProductCatalogItem> items,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_directoryPath);
        foreach (var item in items)
        {
            var filePath = Path.Combine(_directoryPath, $"{SanitizeFileName(item.Sku)}.json");
            var json = JsonSerializer.Serialize(item, JsonOptions);
            await File.WriteAllTextAsync(filePath, json, Encoding.UTF8, cancellationToken);
        }
    }

    public async Task<IReadOnlyList<ProductCatalogItem>> LoadCatalogDocumentsAsync(
        CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(_directoryPath))
        {
            return [];
        }

        var items = new List<ProductCatalogItem>();
        foreach (var file in Directory.GetFiles(_directoryPath, "*.json"))
        {
            var json = await File.ReadAllTextAsync(file, cancellationToken);
            var item = JsonSerializer.Deserialize<ProductCatalogItem>(json, JsonOptions);
            if (item is not null)
            {
                items.Add(item);
            }
        }

        return items;
    }

    private static string SanitizeFileName(string sku)
        => string.Concat(sku.Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_'));
}

public sealed class AzureBlobDocumentStore : IDocumentStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly BlobContainerClient _containerClient;

    public AzureBlobDocumentStore(IOptions<DiscoveryOptions> options)
    {
        var opts = options.Value;
        if (string.IsNullOrWhiteSpace(opts.AzureStorageConnectionString))
        {
            throw new InvalidOperationException("AzureStorageConnectionString não configurado.");
        }

        var serviceClient = new BlobServiceClient(opts.AzureStorageConnectionString);
        _containerClient = serviceClient.GetBlobContainerClient(opts.AzureStorageContainerName);
    }

    public string BackendName => "AzureBlobStorage";

    public async Task SaveCatalogDocumentsAsync(
        IReadOnlyList<ProductCatalogItem> items,
        CancellationToken cancellationToken = default)
    {
        await _containerClient.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
        foreach (var item in items)
        {
            var blobClient = _containerClient.GetBlobClient($"{item.Sku}.json");
            var bytes = JsonSerializer.SerializeToUtf8Bytes(item, JsonOptions);
            using var stream = new MemoryStream(bytes);
            await blobClient.UploadAsync(stream, overwrite: true, cancellationToken);
        }
    }

    public async Task<IReadOnlyList<ProductCatalogItem>> LoadCatalogDocumentsAsync(
        CancellationToken cancellationToken = default)
    {
        if (!await _containerClient.ExistsAsync(cancellationToken))
        {
            return [];
        }

        var items = new List<ProductCatalogItem>();
        await foreach (var blob in _containerClient.GetBlobsAsync(cancellationToken: cancellationToken))
        {
            var blobClient = _containerClient.GetBlobClient(blob.Name);
            var download = await blobClient.DownloadContentAsync(cancellationToken);
            var item = JsonSerializer.Deserialize<ProductCatalogItem>(download.Value.Content.ToString(), JsonOptions);
            if (item is not null)
            {
                items.Add(item);
            }
        }

        return items;
    }
}
