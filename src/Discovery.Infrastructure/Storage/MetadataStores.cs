using System.Collections.Concurrent;
using System.Net;
using Discovery.Domain.Abstractions;
using Discovery.Domain.Models;
using Discovery.Infrastructure.Options;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;

namespace Discovery.Infrastructure.Storage;

public sealed class InMemoryMetadataStore : IMetadataStore
{
    private readonly ConcurrentDictionary<string, ProductDocumentChunk> _chunks = new(StringComparer.OrdinalIgnoreCase);

    public string BackendName => "InMemoryMetadataStore";

    public Task SaveChunksAsync(
        IReadOnlyList<ProductDocumentChunk> chunks,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var chunk in chunks)
        {
            _chunks[chunk.ChunkId] = chunk;
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ProductDocumentChunk>> GetChunksAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<ProductDocumentChunk>>(_chunks.Values.ToArray());
    }

    public Task ClearChunksAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _chunks.Clear();
        return Task.CompletedTask;
    }
}

public sealed class CosmosMetadataStore : IMetadataStore, IDisposable
{
    private readonly CosmosClient _client;
    private readonly string _databaseName;
    private readonly string _containerName;
    private Container? _container;

    public CosmosMetadataStore(IOptions<DiscoveryOptions> options)
    {
        var opts = options.Value;
        if (string.IsNullOrWhiteSpace(opts.CosmosConnectionString))
        {
            throw new InvalidOperationException("CosmosConnectionString não configurado.");
        }

        _databaseName = opts.CosmosDatabaseName;
        _containerName = opts.CosmosContainerName;
        _client = new CosmosClient(
            opts.CosmosConnectionString,
            new CosmosClientOptions
            {
                SerializerOptions = new CosmosSerializationOptions
                {
                    PropertyNamingPolicy = CosmosPropertyNamingPolicy.CamelCase
                }
            });
    }

    public string BackendName => "AzureCosmosDB";

    public async Task SaveChunksAsync(
        IReadOnlyList<ProductDocumentChunk> chunks,
        CancellationToken cancellationToken = default)
    {
        var container = await EnsureContainerAsync(cancellationToken);
        foreach (var chunk in chunks)
        {
            var doc = CosmosChunkDocument.FromChunk(chunk);
            await container.UpsertItemAsync(doc, new PartitionKey(doc.Sku), cancellationToken: cancellationToken);
        }
    }

    public async Task<IReadOnlyList<ProductDocumentChunk>> GetChunksAsync(CancellationToken cancellationToken = default)
    {
        var container = await EnsureContainerAsync(cancellationToken);
        var query = new QueryDefinition("SELECT * FROM c");
        using var iterator = container.GetItemQueryIterator<CosmosChunkDocument>(query);
        var results = new List<ProductDocumentChunk>();

        while (iterator.HasMoreResults)
        {
            var page = await iterator.ReadNextAsync(cancellationToken);
            foreach (var doc in page)
            {
                results.Add(doc.ToChunk());
            }
        }

        return results;
    }

    public async Task ClearChunksAsync(CancellationToken cancellationToken = default)
    {
        var database = _client.GetDatabase(_databaseName);
        var container = database.GetContainer(_containerName);
        try
        {
            await container.DeleteContainerAsync(cancellationToken: cancellationToken);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // Ignore when container does not yet exist.
        }

        _container = null;
    }

    private async Task<Container> EnsureContainerAsync(CancellationToken cancellationToken)
    {
        if (_container is not null)
        {
            return _container;
        }

        var dbResponse = await _client.CreateDatabaseIfNotExistsAsync(_databaseName, cancellationToken: cancellationToken);
        var containerResponse = await dbResponse.Database.CreateContainerIfNotExistsAsync(
            new ContainerProperties(_containerName, "/sku"),
            cancellationToken: cancellationToken);

        _container = containerResponse.Container;
        return _container;
    }

    public void Dispose() => _client.Dispose();

    private sealed record CosmosChunkDocument(
        string Id,
        string Sku,
        string ProductName,
        string Category,
        string SourceType,
        string SectionTitle,
        string Content,
        float[] Embedding,
        bool IsQuarantined,
        string? QuarantineReason)
    {
        public static CosmosChunkDocument FromChunk(ProductDocumentChunk chunk) => new(
            chunk.ChunkId,
            chunk.Sku,
            chunk.ProductName,
            chunk.Category,
            chunk.SourceType,
            chunk.SectionTitle,
            chunk.Content,
            chunk.Embedding,
            chunk.IsQuarantined,
            chunk.QuarantineReason);

        public ProductDocumentChunk ToChunk() => new(
            Id,
            Sku,
            ProductName,
            Category,
            SourceType,
            SectionTitle,
            Content,
            Embedding,
            IsQuarantined,
            QuarantineReason);
    }
}
