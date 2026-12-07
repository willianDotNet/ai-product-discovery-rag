# Architecture — `ai-product-discovery-rag` (Loja Lumina)

## Overview

**ai-product-discovery-rag** strictly separates four responsibilities:

1. **Commercial Authority (`ICatalogAuthorityService`):** holds real prices, currency, and stock per `SKU`. No LLM or datasheet text can alter or invent commercial values.
2. **Document and Metadata Storage (`IDocumentStore` / `IMetadataStore`):** persists datasheets and FAQs in **Azure Blob Storage** (or `LocalDocumentStore`) and *chunks* + embeddings in **Azure Cosmos DB** (or `InMemoryMetadataStore`).
3. **RAG Pipeline & Guardrails (`RagDiscoveryService`):** applies *prompt injection* detection at ingress and indexing, runs PII redaction (`PiiRedactor`), computes cosine vector similarity, requires sufficient minimum evidence before answering, and injects authoritative pricing/stock after generation via `Microsoft.Extensions.AI` (`IChatClient` and `IEmbeddingGenerator<string, Embedding<float>>`).
4. **Observability (`DiscoveryTelemetry`):** emits OpenTelemetry spans and metrics (`discovery.retrieval.latency_ms`, `discovery.generation.latency_ms`, `discovery.guardrail.injection_blocks`, `discovery.guardrail.pii_redactions`, `discovery.provider.calls`).

## Discovery Flow and Protections

```mermaid
flowchart TD
    User[Client / React UI] -->|POST /api/discovery/ask| Api[Discovery.Api Minimal API]
    Api --> Pii[PiiRedactor: CPF, Email, Phone, Card]
    Pii --> Guard{PromptInjectionGuard}
    Guard -->|Blocked| Blocked[Response BlockedByGuardrail = true]
    Guard -->|Safe| Embed[IEmbeddingGenerator<br/>Local / Ollama / OpenAI / Foundry]
    Embed --> Meta[(IMetadataStore<br/>Cosmos DB / InMemory)]
    Meta -->|Filter !IsQuarantined + Similarity| Evidence{Evidence >= Threshold?}
    Evidence -->|No| Missing[HasSufficientEvidence = false<br/>No speculation]
    Evidence -->|Yes| Chat[IChatClient via Microsoft.Extensions.AI<br/>LocalDeterministic / Ollama / OpenAI / Anthropic / Foundry]
    Chat --> Verify[Strict validation of cited ChunkIds]
    Verify --> Auth[(ICatalogAuthorityService<br/>Real Price & Stock)]
    Auth --> Resp[Auditable DiscoveryResponse + OpenTelemetry]
```

## Indexing and Chunk Quarantine Flow

```mermaid
sequenceDiagram
    participant Op as POST /api/documents/index
    participant Auth as ICatalogAuthorityService
    participant Blob as AzureBlobDocumentStore / Local
    participant Guard as PromptInjectionGuard
    participant Emb as IEmbeddingGenerator
    participant Cosmos as CosmosMetadataStore / InMemory

    Op->>Auth: Load official catalog (SKUs, datasheets, FAQs)
    Op->>Blob: Save raw documents by SKU
    loop For each chunk (datasheet, faq, external)
        Op->>Guard: InspectCatalogChunk(content)
        alt Chunk suspected of injection
            Guard-->>Op: Block and mark IsQuarantined = true
        else Clean chunk
            Op->>Emb: GenerateAsync(text)
            Emb-->>Op: Embedding float[]
        end
    end
    Op->>Cosmos: Persist active chunks + quarantine metadata
```
