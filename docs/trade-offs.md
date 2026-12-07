# Technical Trade-offs

| Decision | Alternative Considered | Chosen Trade-off |
|---|---|---|
| Deterministic local embeddings via n-gram/TF-IDF hashing as the default fallback | Requiring Ollama or OpenAI even to run tests and local demos | Guarantees 100% offline, reproducible, and free execution in CI and development; neural providers (`OpenAI`, `Ollama`, `AzureFoundry`) can be enabled via configuration for stronger semantic understanding of complex synonyms. |
| In-memory vector search over chunks retrieved from `IMetadataStore` (Cosmos DB / InMemory) | Dedicated vector database (Qdrant / pgvector / Azure AI Search) | Reduces infrastructure for a small/medium e-commerce catalog and keeps Cosmos DB as a single store for metadata + vectors; for catalogs with hundreds of thousands of SKUs, migrating to a native vector index (Cosmos DB Vector Search or Azure AI Search) is recommended. |
| Direct HTTP adapters implementing `IChatClient` and `IEmbeddingGenerator` | Distinct proprietary SDKs per provider in business code | Keeps the domain and RAG pipeline decoupled via `Microsoft.Extensions.AI`, at the cost of maintaining only thin HTTP serialization adapters. |
| Regex-based PII redaction + algorithmic validation (CPF and Luhn) | Dedicated NER model for anonymization | Sub-millisecond latency before any external call, zero extra model dependency; can be complemented by an NER classifier in production evolution. |
