# ADR 001: Grounded RAG with Strict Separation of Authoritative Pricing and Stock

- **Status:** Accepted
- **Date:** 2026-12-07
- **Context:** LLM-based assistants often mix descriptive text with commercial values, risking hallucinated past promotional prices, invented stock availability, or manipulation via *prompt injection* in external FAQs/comments.

## Decision

1. **Prices and stock never come from the LLM context:** `RagDiscoveryService` queries `ICatalogAuthorityService` by `SKU` after the generation step and overwrites `AuthoritativePrice`, `Currency`, `AuthoritativeStockQuantity`, and `InStock` directly from the trusted source.
2. **Citations verified by `ChunkId`:** Every recommendation returned by `IChatClient` must map to `ChunkId`s that were actually retrieved and not quarantined in that query; recommendations without valid evidence are discarded.
3. **Abstraction via `Microsoft.Extensions.AI`:** All providers (`LocalDeterministic`, `Ollama`, `OpenAI`, `Anthropic`, `AzureFoundry`) implement `IChatClient` and `IEmbeddingGenerator<string, Embedding<float>>`, enabling objective `Recall@K` comparison and swapping without coupling.
4. **Fail-closed on missing evidence:** If maximum similarity falls below `MinimumSimilarityScore` or no specification is confirmed, the service returns `HasSufficientEvidence = false` and `MissingInformationNotice` instead of speculating.

## Consequences

- **Positive:** Auditable responses, zero price/stock hallucination, 100% deterministic offline execution in tests/CI via `LocalDeterministic`, and easy regression measurement with `RelevanceEvaluator`.
- **Negative / Trade-offs:** Requires keeping `SKU` consistent between the vector index and the authoritative catalog API; overly generic queries may trigger the insufficient-evidence rule if the similarity threshold is too strict.
