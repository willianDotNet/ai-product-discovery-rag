# Project Evolution (MVP -> Production)

## Phase 1 — MVP (Implemented)
- Fictional **Loja Lumina** catalog (`samples/catalog-datasheets.json`) with datasheets and FAQs.
- Section/FAQ chunking, indexing, and cosine-similarity retrieval.
- Recommendations with exact `ChunkId` citations and price/stock merging via `ICatalogAuthorityService`.

## Phase 2 — Reliable and Multi-Provider Evolution (Implemented)
- Unified abstraction with `Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator`) for `LocalDeterministic`, `Ollama`, `OpenAI`, `Anthropic`, and `AzureFoundry`.
- **Prompt Injection** guardrails (on user queries and during indexing with chunk quarantine) and **PII Redaction** (email, CPF, phone, and credit card).
- Explicit handling of **missing information** (`HasSufficientEvidence = false`).
- Automated evaluation of **Recall@K**, grounding accuracy, and cross-provider comparison (`RelevanceEvaluator`).
- Pluggable persistence for **Azure Blob Storage** and **Azure Cosmos DB**, plus **OpenTelemetry** instrumentation.

## Phase 3 — Suggested Next Steps
- Hybrid reranking (BM25 + dense embeddings) and native vector indexing in Cosmos DB (`VectorDistance`).
- Semantic caching of frequent queries with event-driven invalidation on catalog updates.
- SSE streaming in the React UI using `IChatClient.GetStreamingResponseAsync`.
