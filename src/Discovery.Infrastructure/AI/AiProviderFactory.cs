using Discovery.Domain.Models;
using Discovery.Infrastructure.Options;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Discovery.Infrastructure.AI;

public sealed record ResolvedAiProvider(
    string ProviderName,
    string ModelName,
    IChatClient ChatClient,
    IEmbeddingGenerator<string, Embedding<float>> EmbeddingGenerator);

public interface IAiProviderFactory
{
    IReadOnlyList<ProviderDescriptor> GetProviders();
    ResolvedAiProvider Resolve(string? providerName, string? modelOverride = null);
}

public sealed class AiProviderFactory : IAiProviderFactory
{
    private readonly DiscoveryOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;

    public AiProviderFactory(IOptions<DiscoveryOptions> options, IHttpClientFactory httpClientFactory)
    {
        _options = options.Value;
        _httpClientFactory = httpClientFactory;
    }

    public IReadOnlyList<ProviderDescriptor> GetProviders() =>
    [
        new(
            "LocalDeterministic",
            "Local Deterministic (Offline RAG)",
            "lumina-grounded-extractive-v1",
            Configured: true,
            RequiresApiKey: false,
            SupportsEmbeddings: true,
            Notes: "Execução 100% local e determinística com embeddings n-gram/TF-IDF hashing e geração extrativa grounded."),
        new(
            "Ollama",
            "Ollama (Local LLM)",
            _options.OllamaChatModel,
            Configured: !string.IsNullOrWhiteSpace(_options.OllamaBaseUrl),
            RequiresApiKey: false,
            SupportsEmbeddings: true,
            Notes: "Configure Discovery__OllamaBaseUrl (ex.: http://localhost:11434)."),
        new(
            "OpenAI",
            "OpenAI",
            _options.OpenAiChatModel,
            Configured: !string.IsNullOrWhiteSpace(_options.OpenAiApiKey),
            RequiresApiKey: true,
            SupportsEmbeddings: true,
            Notes: "Configure Discovery__OpenAiApiKey para usar chat e embeddings OpenAI."),
        new(
            "Anthropic",
            "Anthropic Claude",
            _options.AnthropicModel,
            Configured: !string.IsNullOrWhiteSpace(_options.AnthropicApiKey),
            RequiresApiKey: true,
            SupportsEmbeddings: false,
            Notes: "Configure Discovery__AnthropicApiKey. Usa embeddings locais determinísticos para recuperação vetorial."),
        new(
            "AzureFoundry",
            "Microsoft Foundry / Azure AI Services",
            _options.AzureFoundryChatModel,
            Configured: !string.IsNullOrWhiteSpace(_options.AzureFoundryEndpoint) && !string.IsNullOrWhiteSpace(_options.AzureFoundryApiKey),
            RequiresApiKey: true,
            SupportsEmbeddings: true,
            Notes: "Configure Discovery__AzureFoundryEndpoint e Discovery__AzureFoundryApiKey.")
    ];

    public ResolvedAiProvider Resolve(string? providerName, string? modelOverride = null)
    {
        var normalized = string.IsNullOrWhiteSpace(providerName)
            ? "LocalDeterministic"
            : providerName.Trim();

        return normalized.ToLowerInvariant() switch
        {
            "localdeterministic" or "local" => new ResolvedAiProvider(
                "LocalDeterministic",
                string.IsNullOrWhiteSpace(modelOverride) ? "lumina-grounded-extractive-v1" : modelOverride,
                new LocalDeterministicChatClient(),
                new LocalDeterministicEmbeddingGenerator()),

            "openai" => ResolveOpenAi(modelOverride),
            "anthropic" or "claude" => ResolveAnthropic(modelOverride),
            "ollama" => ResolveOllama(modelOverride),
            "azurefoundry" or "foundry" => ResolveAzureFoundry(modelOverride),

            _ => throw new ArgumentException($"Provedor de IA desconhecido: '{providerName}'.", nameof(providerName))
        };
    }

    private ResolvedAiProvider ResolveOpenAi(string? modelOverride)
    {
        if (string.IsNullOrWhiteSpace(_options.OpenAiApiKey))
        {
            throw new InvalidOperationException("O provedor 'OpenAI' não está configurado. Defina Discovery__OpenAiApiKey.");
        }

        var client = _httpClientFactory.CreateClient("AiProvider");
        var model = string.IsNullOrWhiteSpace(modelOverride) ? _options.OpenAiChatModel : modelOverride;
        return new ResolvedAiProvider(
            "OpenAI",
            model,
            new OpenAiChatClientAdapter(client, _options.OpenAiBaseUrl, _options.OpenAiApiKey, model),
            new OpenAiEmbeddingAdapter(client, _options.OpenAiBaseUrl, _options.OpenAiApiKey, _options.OpenAiEmbeddingModel));
    }

    private ResolvedAiProvider ResolveAnthropic(string? modelOverride)
    {
        if (string.IsNullOrWhiteSpace(_options.AnthropicApiKey))
        {
            throw new InvalidOperationException("O provedor 'Anthropic' não está configurado. Defina Discovery__AnthropicApiKey.");
        }

        var client = _httpClientFactory.CreateClient("AiProvider");
        var model = string.IsNullOrWhiteSpace(modelOverride) ? _options.AnthropicModel : modelOverride;
        return new ResolvedAiProvider(
            "Anthropic",
            model,
            new AnthropicChatClientAdapter(client, _options.AnthropicBaseUrl, _options.AnthropicApiKey, model),
            new LocalDeterministicEmbeddingGenerator());
    }

    private ResolvedAiProvider ResolveOllama(string? modelOverride)
    {
        if (string.IsNullOrWhiteSpace(_options.OllamaBaseUrl))
        {
            throw new InvalidOperationException("O provedor 'Ollama' não está configurado. Defina Discovery__OllamaBaseUrl.");
        }

        var client = _httpClientFactory.CreateClient("AiProvider");
        var model = string.IsNullOrWhiteSpace(modelOverride) ? _options.OllamaChatModel : modelOverride;
        return new ResolvedAiProvider(
            "Ollama",
            model,
            new OllamaChatClientAdapter(client, _options.OllamaBaseUrl, model),
            new OllamaEmbeddingAdapter(client, _options.OllamaBaseUrl, _options.OllamaEmbeddingModel));
    }

    private ResolvedAiProvider ResolveAzureFoundry(string? modelOverride)
    {
        if (string.IsNullOrWhiteSpace(_options.AzureFoundryEndpoint) || string.IsNullOrWhiteSpace(_options.AzureFoundryApiKey))
        {
            throw new InvalidOperationException("O provedor 'AzureFoundry' não está configurado. Defina Discovery__AzureFoundryEndpoint e Discovery__AzureFoundryApiKey.");
        }

        var client = _httpClientFactory.CreateClient("AiProvider");
        var model = string.IsNullOrWhiteSpace(modelOverride) ? _options.AzureFoundryChatModel : modelOverride;
        return new ResolvedAiProvider(
            "AzureFoundry",
            model,
            new AzureFoundryChatClientAdapter(client, _options.AzureFoundryEndpoint, _options.AzureFoundryApiKey, model),
            new AzureFoundryEmbeddingAdapter(client, _options.AzureFoundryEndpoint, _options.AzureFoundryApiKey, _options.AzureFoundryEmbeddingModel));
    }
}
