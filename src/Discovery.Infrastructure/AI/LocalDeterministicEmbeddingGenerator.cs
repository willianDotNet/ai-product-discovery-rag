using Microsoft.Extensions.AI;

namespace Discovery.Infrastructure.AI;

public sealed class LocalDeterministicEmbeddingGenerator
    : IEmbeddingGenerator<string, Embedding<float>>
{
    public EmbeddingGeneratorMetadata Metadata { get; } =
        new("LocalDeterministic", new Uri("local://deterministic-embeddings"), "lumina-tfidf-hash-v1", TextEmbeddingMath.Dimensions);

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var embeddings = new GeneratedEmbeddings<Embedding<float>>();
        foreach (var value in values)
        {
            var vector = TextEmbeddingMath.ComputeEmbedding(value);
            embeddings.Add(new Embedding<float>(vector)
            {
                ModelId = Metadata.DefaultModelId
            });
        }

        return Task.FromResult(embeddings);
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceType == typeof(EmbeddingGeneratorMetadata) ? Metadata : null;

    public void Dispose()
    {
    }
}
