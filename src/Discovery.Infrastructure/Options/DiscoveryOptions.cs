namespace Discovery.Infrastructure.Options;

public sealed class DiscoveryOptions
{
    public const string SectionName = "Discovery";

    public string CatalogFilePath { get; set; } = "samples/catalog-datasheets.json";
    public string LocalDocumentStorePath { get; set; } = Path.Combine(Path.GetTempPath(), "lumina-docstore");

    public string? AzureStorageConnectionString { get; set; }
    public string AzureStorageContainerName { get; set; } = "lumina-datasheets";

    public string? CosmosConnectionString { get; set; }
    public string CosmosDatabaseName { get; set; } = "lumina-discovery";
    public string CosmosContainerName { get; set; } = "chunks";

    public string? OpenAiApiKey { get; set; }
    public string OpenAiBaseUrl { get; set; } = "https://api.openai.com/v1";
    public string OpenAiChatModel { get; set; } = "gpt-4o-mini";
    public string OpenAiEmbeddingModel { get; set; } = "text-embedding-3-small";

    public string? AnthropicApiKey { get; set; }
    public string AnthropicBaseUrl { get; set; } = "https://api.anthropic.com/v1";
    public string AnthropicModel { get; set; } = "claude-3-5-sonnet-latest";

    public string? OllamaBaseUrl { get; set; }
    public string OllamaChatModel { get; set; } = "llama3.2";
    public string OllamaEmbeddingModel { get; set; } = "nomic-embed-text";

    public string? AzureFoundryEndpoint { get; set; }
    public string? AzureFoundryApiKey { get; set; }
    public string AzureFoundryChatModel { get; set; } = "gpt-4o-mini";
    public string AzureFoundryEmbeddingModel { get; set; } = "text-embedding-3-small";

    public double MinimumSimilarityScore { get; set; } = 0.14;
}
