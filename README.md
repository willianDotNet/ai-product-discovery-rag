# ai-product-discovery-rag — Product Discovery Assistant (Loja Lumina)

A **RAG (Retrieval-Augmented Generation)** product discovery assistant for the fictional store **Loja Lumina**. Customers describe what they are looking for in natural language and receive recommendations backed **exclusively** by catalog datasheets and FAQs, with verifiable citations and pricing/stock always queried from the authoritative API.

## Why This Project and These Technologies Were Chosen

Product search is easy to reason about and makes it straightforward to evaluate whether AI adds value without inventing features, prices, or availability. Separating catalog data, retrieval, the model, and presentation makes responses auditable and allows quality to be measured. The LLM should guide discovery, never alter commercial data on its own; prices and stock remain determined by trusted APIs.

### How Each Technology Fits Together

- **C# & .NET 10 (`Discovery.Domain`, `Discovery.Infrastructure`, `Discovery.Api`):** structure the minimal API, domain guardrails, and automated tests with strong typing and low latency.
- **`Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator<string, Embedding<float>>`):** decouples the RAG pipeline from language and embedding providers. The system runs 100% offline with `LocalDeterministic` and supports **Ollama**, **OpenAI**, **Anthropic Claude**, and **Microsoft Foundry / Azure AI Services** through the same contracts.
- **Strictly Grounded RAG & Evaluation (`RelevanceEvaluator`):** splits datasheets and FAQs into auditable chunks (`ChunkId`), applies cosine similarity search, blocks speculative answers when evidence is lacking (`HasSufficientEvidence = false`), and computes `Recall@K` and citation accuracy on a synthetic benchmark.
- **Guardrails (`PromptInjectionGuard` and `PiiRedactor`):** `PromptInjectionGuard` blocks attacks both in customer queries and in tampered snippets during indexing (chunk quarantine); `PiiRedactor` masks emails, CPFs, phone numbers, and credit cards before any data is sent to AI providers.
- **Azure Blob Storage & Azure Cosmos DB (with local fallbacks):** `AzureBlobDocumentStore` persists raw catalog documents and `CosmosMetadataStore` stores indexed chunks and embeddings; when unconfigured, `LocalDocumentStore` and `InMemoryMetadataStore` ensure immediate cloud-free execution.
- **React + TypeScript (`src/web`):** **Loja Lumina** UI with natural-language search, provider selector, PII/prompt-injection alerts, cards with citations and authoritative pricing/stock, and a `Recall@K` evaluation panel.
- **OpenTelemetry (`DiscoveryTelemetry`):** records retrieval and generation latency, prompt-injection blocks, PII redactions, and calls per provider/model.

---

## Repository Structure

```text
ai-product-discovery-rag/
├── ai-product-discovery-rag.slnx
├── samples/
│   └── catalog-datasheets.json
├── docs/
│   ├── architecture.md
│   ├── evolution.md
│   ├── trade-offs.md
│   └── adr/001-grounded-rag-and-authoritative-pricing.md
├── src/
│   ├── Discovery.Domain/           # Entities, PromptInjectionGuard, PiiRedactor, RelevanceEvaluator
│   ├── Discovery.Infrastructure/   # Microsoft.Extensions.AI adapters, RAG, Blob/Cosmos + fallbacks, OTEL
│   ├── Discovery.Api/              # Minimal APIs (.NET 10) + Dockerfile
│   └── web/                        # React + TypeScript + Vite frontend
└── tests/
    └── Discovery.Tests/            # Unit and integration tests (xUnit)
```

---

## Step-by-Step Execution (Local and Without Paid Keys)

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/) (`10.0.x`)
- [Node.js 20+](https://nodejs.org/) and `npm`

### 1. Restore, build, and run tests (.NET)
```bash
dotnet restore ai-product-discovery-rag.slnx
dotnet test ai-product-discovery-rag.slnx
```

### 2. Start the API (`Discovery.Api`)
From the repository root:
```bash
dotnet run --project src/Discovery.Api --urls http://localhost:5080
```
Main endpoints available at `http://localhost:5080`:
- `GET /health`
- `GET /api/catalog`
- `GET /api/providers`
- `POST /api/documents/index`
- `POST /api/discovery/ask`
- `POST /api/evaluation/run`

### 3. Start the React Frontend (`src/web`)
In another terminal:
```bash
cd src/web
npm install
npm run dev
```
Open `http://localhost:5173`. The Vite proxy automatically forwards `/api` and `/health` to `http://localhost:5080`.

### 4. (Optional) Run with External Providers or Azure Emulators
Copy `.env.example` to `.env` and fill in only what you want to enable:
- **Local Ollama:** `Discovery__OllamaBaseUrl=http://localhost:11434`
- **OpenAI:** `Discovery__OpenAiApiKey=sk-...`
- **Anthropic Claude:** `Discovery__AnthropicApiKey=sk-ant-...`
- **Microsoft Foundry / Azure AI Services:** `Discovery__AzureFoundryEndpoint=...` and `Discovery__AzureFoundryApiKey=...`
- **Azure Blob Storage / Cosmos DB:** `Discovery__AzureStorageConnectionString=...` and `Discovery__CosmosConnectionString=...`

Or start API + Frontend via Docker Compose:
```bash
docker compose up --build
```
