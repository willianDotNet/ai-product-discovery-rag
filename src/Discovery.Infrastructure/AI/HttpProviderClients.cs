using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;

namespace Discovery.Infrastructure.AI;

internal static class HttpJsonHelper
{
    public static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static async Task<JsonDocument> PostJsonAsync(
        HttpClient client,
        string url,
        object payload,
        Action<HttpRequestMessage>? configureHeaders,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload, options: SerializerOptions)
        };

        configureHeaders?.Invoke(request);

        using var response = await client.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Provider endpoint '{url}' returned {(int)response.StatusCode} ({response.ReasonPhrase}): {body}",
                null,
                response.StatusCode);
        }

        return JsonDocument.Parse(body);
    }
}

public sealed class OpenAiChatClientAdapter : IChatClient
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;
    private readonly string _apiKey;
    private readonly string _defaultModel;

    public OpenAiChatClientAdapter(
        HttpClient httpClient,
        string baseUrl,
        string apiKey,
        string defaultModel,
        string providerName = "OpenAI")
    {
        _httpClient = httpClient;
        _baseUrl = baseUrl.TrimEnd('/');
        _apiKey = apiKey;
        _defaultModel = defaultModel;
        Metadata = new ChatClientMetadata(providerName, new Uri(_baseUrl), defaultModel);
    }

    public ChatClientMetadata Metadata { get; }

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var model = options?.ModelId ?? _defaultModel;
        var payload = new
        {
            model,
            temperature = options?.Temperature ?? 0.1f,
            response_format = new { type = "json_object" },
            messages = messages.Select(static m => new
            {
                role = m.Role == ChatRole.System ? "system" : m.Role == ChatRole.Assistant ? "assistant" : "user",
                content = m.Text ?? string.Empty
            })
        };

        using var doc = await HttpJsonHelper.PostJsonAsync(
            _httpClient,
            $"{_baseUrl}/chat/completions",
            payload,
            req => req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey),
            cancellationToken);

        var content = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? string.Empty;

        return new ChatResponse(new ChatMessage(ChatRole.Assistant, content)) { ModelId = model };
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, response.Text);
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceType == typeof(ChatClientMetadata) ? Metadata : null;

    public void Dispose()
    {
    }
}

public sealed class OpenAiEmbeddingAdapter : IEmbeddingGenerator<string, Embedding<float>>
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;
    private readonly string _apiKey;
    private readonly string _defaultModel;

    public OpenAiEmbeddingAdapter(
        HttpClient httpClient,
        string baseUrl,
        string apiKey,
        string defaultModel,
        string providerName = "OpenAI")
    {
        _httpClient = httpClient;
        _baseUrl = baseUrl.TrimEnd('/');
        _apiKey = apiKey;
        _defaultModel = defaultModel;
        Metadata = new EmbeddingGeneratorMetadata(providerName, new Uri(_baseUrl), defaultModel);
    }

    public EmbeddingGeneratorMetadata Metadata { get; }

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var input = values.ToArray();
        var model = options?.ModelId ?? _defaultModel;
        var payload = new { model, input };

        using var doc = await HttpJsonHelper.PostJsonAsync(
            _httpClient,
            $"{_baseUrl}/embeddings",
            payload,
            req => req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey),
            cancellationToken);

        var result = new GeneratedEmbeddings<Embedding<float>>();
        foreach (var item in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            var vector = item.GetProperty("embedding").EnumerateArray().Select(static x => x.GetSingle()).ToArray();
            result.Add(new Embedding<float>(vector) { ModelId = model });
        }

        return result;
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceType == typeof(EmbeddingGeneratorMetadata) ? Metadata : null;

    public void Dispose()
    {
    }
}

public sealed class AnthropicChatClientAdapter : IChatClient
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;
    private readonly string _apiKey;
    private readonly string _defaultModel;

    public AnthropicChatClientAdapter(
        HttpClient httpClient,
        string baseUrl,
        string apiKey,
        string defaultModel)
    {
        _httpClient = httpClient;
        _baseUrl = baseUrl.TrimEnd('/');
        _apiKey = apiKey;
        _defaultModel = defaultModel;
        Metadata = new ChatClientMetadata("Anthropic", new Uri(_baseUrl), defaultModel);
    }

    public ChatClientMetadata Metadata { get; }

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var model = options?.ModelId ?? _defaultModel;
        var messageList = messages.ToList();
        var systemPrompt = string.Join("\n\n", messageList.Where(static m => m.Role == ChatRole.System).Select(static m => m.Text));
        var conversation = messageList
            .Where(static m => m.Role != ChatRole.System)
            .Select(static m => new
            {
                role = m.Role == ChatRole.Assistant ? "assistant" : "user",
                content = m.Text ?? string.Empty
            })
            .ToArray();

        var payload = new
        {
            model,
            max_tokens = options?.MaxOutputTokens ?? 1024,
            temperature = options?.Temperature ?? 0.1f,
            system = systemPrompt,
            messages = conversation
        };

        using var doc = await HttpJsonHelper.PostJsonAsync(
            _httpClient,
            $"{_baseUrl}/messages",
            payload,
            req =>
            {
                req.Headers.Add("x-api-key", _apiKey);
                req.Headers.Add("anthropic-version", "2023-06-01");
            },
            cancellationToken);

        var text = string.Join(
            "\n",
            doc.RootElement.GetProperty("content")
                .EnumerateArray()
                .Where(static item => item.TryGetProperty("text", out _))
                .Select(static item => item.GetProperty("text").GetString() ?? string.Empty));

        return new ChatResponse(new ChatMessage(ChatRole.Assistant, text)) { ModelId = model };
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, response.Text);
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceType == typeof(ChatClientMetadata) ? Metadata : null;

    public void Dispose()
    {
    }
}

public sealed class OllamaChatClientAdapter : IChatClient
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;
    private readonly string _defaultModel;

    public OllamaChatClientAdapter(HttpClient httpClient, string baseUrl, string defaultModel)
    {
        _httpClient = httpClient;
        _baseUrl = baseUrl.TrimEnd('/');
        _defaultModel = defaultModel;
        Metadata = new ChatClientMetadata("Ollama", new Uri(_baseUrl), defaultModel);
    }

    public ChatClientMetadata Metadata { get; }

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var model = options?.ModelId ?? _defaultModel;
        var payload = new
        {
            model,
            stream = false,
            format = "json",
            options = new { temperature = options?.Temperature ?? 0.1f },
            messages = messages.Select(static m => new
            {
                role = m.Role == ChatRole.System ? "system" : m.Role == ChatRole.Assistant ? "assistant" : "user",
                content = m.Text ?? string.Empty
            })
        };

        using var doc = await HttpJsonHelper.PostJsonAsync(
            _httpClient,
            $"{_baseUrl}/api/chat",
            payload,
            null,
            cancellationToken);

        var content = doc.RootElement
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? string.Empty;

        return new ChatResponse(new ChatMessage(ChatRole.Assistant, content)) { ModelId = model };
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, response.Text);
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceType == typeof(ChatClientMetadata) ? Metadata : null;

    public void Dispose()
    {
    }
}

public sealed class OllamaEmbeddingAdapter : IEmbeddingGenerator<string, Embedding<float>>
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;
    private readonly string _defaultModel;

    public OllamaEmbeddingAdapter(HttpClient httpClient, string baseUrl, string defaultModel)
    {
        _httpClient = httpClient;
        _baseUrl = baseUrl.TrimEnd('/');
        _defaultModel = defaultModel;
        Metadata = new EmbeddingGeneratorMetadata("Ollama", new Uri(_baseUrl), defaultModel);
    }

    public EmbeddingGeneratorMetadata Metadata { get; }

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var model = options?.ModelId ?? _defaultModel;
        var input = values.ToArray();
        var payload = new { model, input };

        using var doc = await HttpJsonHelper.PostJsonAsync(
            _httpClient,
            $"{_baseUrl}/api/embed",
            payload,
            null,
            cancellationToken);

        var result = new GeneratedEmbeddings<Embedding<float>>();
        foreach (var item in doc.RootElement.GetProperty("embeddings").EnumerateArray())
        {
            var vector = item.EnumerateArray().Select(static x => x.GetSingle()).ToArray();
            result.Add(new Embedding<float>(vector) { ModelId = model });
        }

        return result;
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceType == typeof(EmbeddingGeneratorMetadata) ? Metadata : null;

    public void Dispose()
    {
    }
}

public sealed class AzureFoundryChatClientAdapter : IChatClient
{
    private readonly HttpClient _httpClient;
    private readonly string _endpoint;
    private readonly string _apiKey;
    private readonly string _defaultModel;

    public AzureFoundryChatClientAdapter(HttpClient httpClient, string endpoint, string apiKey, string defaultModel)
    {
        _httpClient = httpClient;
        _endpoint = endpoint.TrimEnd('/');
        _apiKey = apiKey;
        _defaultModel = defaultModel;
        Metadata = new ChatClientMetadata("AzureFoundry", new Uri(_endpoint), defaultModel);
    }

    public ChatClientMetadata Metadata { get; }

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var model = options?.ModelId ?? _defaultModel;
        var payload = new
        {
            model,
            temperature = options?.Temperature ?? 0.1f,
            messages = messages.Select(static m => new
            {
                role = m.Role == ChatRole.System ? "system" : m.Role == ChatRole.Assistant ? "assistant" : "user",
                content = m.Text ?? string.Empty
            })
        };

        var url = $"{_endpoint}/models/chat/completions?api-version=2024-05-01-preview";
        using var doc = await HttpJsonHelper.PostJsonAsync(
            _httpClient,
            url,
            payload,
            req => req.Headers.Add("api-key", _apiKey),
            cancellationToken);

        var content = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? string.Empty;

        return new ChatResponse(new ChatMessage(ChatRole.Assistant, content)) { ModelId = model };
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, response.Text);
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceType == typeof(ChatClientMetadata) ? Metadata : null;

    public void Dispose()
    {
    }
}

public sealed class AzureFoundryEmbeddingAdapter : IEmbeddingGenerator<string, Embedding<float>>
{
    private readonly HttpClient _httpClient;
    private readonly string _endpoint;
    private readonly string _apiKey;
    private readonly string _defaultModel;

    public AzureFoundryEmbeddingAdapter(HttpClient httpClient, string endpoint, string apiKey, string defaultModel)
    {
        _httpClient = httpClient;
        _endpoint = endpoint.TrimEnd('/');
        _apiKey = apiKey;
        _defaultModel = defaultModel;
        Metadata = new EmbeddingGeneratorMetadata("AzureFoundry", new Uri(_endpoint), defaultModel);
    }

    public EmbeddingGeneratorMetadata Metadata { get; }

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var model = options?.ModelId ?? _defaultModel;
        var input = values.ToArray();
        var payload = new { model, input };
        var url = $"{_endpoint}/models/embeddings?api-version=2024-05-01-preview";

        using var doc = await HttpJsonHelper.PostJsonAsync(
            _httpClient,
            url,
            payload,
            req => req.Headers.Add("api-key", _apiKey),
            cancellationToken);

        var result = new GeneratedEmbeddings<Embedding<float>>();
        foreach (var item in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            var vector = item.GetProperty("embedding").EnumerateArray().Select(static x => x.GetSingle()).ToArray();
            result.Add(new Embedding<float>(vector) { ModelId = model });
        }

        return result;
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceType == typeof(EmbeddingGeneratorMetadata) ? Metadata : null;

    public void Dispose()
    {
    }
}
