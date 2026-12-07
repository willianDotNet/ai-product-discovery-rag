export interface ProviderDescriptor {
  name: string;
  displayName: string;
  defaultModel: string;
  configured: boolean;
  requiresApiKey: boolean;
  supportsEmbeddings: boolean;
  notes: string;
}

export interface DiscoveryCitation {
  chunkId: string;
  sku: string;
  sourceType: string;
  sectionTitle: string;
  excerpt: string;
  similarityScore: number;
}

export interface DiscoveryRecommendation {
  sku: string;
  productName: string;
  category: string;
  authoritativePrice: number;
  currency: string;
  authoritativeStockQuantity: number;
  inStock: boolean;
  reasoning: string;
  matchedSpecs: string[];
  citations: DiscoveryCitation[];
}

export interface DiscoveryResponse {
  queryId: string;
  redactedQuery: string;
  piiRedactionApplied: boolean;
  piiEntitiesRedacted: string[];
  blockedByGuardrail: boolean;
  guardrailReason: string | null;
  hasSufficientEvidence: boolean;
  missingInformationNotice: string | null;
  answer: string;
  recommendations: DiscoveryRecommendation[];
  citations: DiscoveryCitation[];
  providerUsed: string;
  modelUsed: string;
  retrievalLatencyMs: number;
  generationLatencyMs: number;
  quarantinedChunksSkipped: number;
}

export interface ProductCatalogItem {
  sku: string;
  name: string;
  category: string;
  brand: string;
  price: number;
  currency: string;
  stockQuantity: number;
  isAvailable: boolean;
  shortSummary: string;
}

export interface EvaluationCaseResult {
  caseId: string;
  query: string;
  expectedSkus: string[];
  retrievedSkus: string[];
  recallAtK: number;
  groundingAccurate: boolean;
  insufficientEvidenceCorrect: boolean;
  latencyMs: number;
}

export interface EvaluationProviderReport {
  provider: string;
  model: string;
  topK: number;
  totalCases: number;
  meanRecallAtK: number;
  citationGroundingAccuracy: number;
  missingInfoAccuracy: number;
  averageLatencyMs: number;
  cases: EvaluationCaseResult[];
}

export interface EvaluationRunResult {
  executedAtUtc: string;
  topK: number;
  providerReports: EvaluationProviderReport[];
}

export interface IndexingReport {
  totalCatalogItems: number;
  totalChunksProcessed: number;
  indexedChunks: number;
  quarantinedChunks: number;
  quarantinedDetails: {
    chunkId: string;
    sku: string;
    sourceType: string;
    reason: string;
  }[];
  storageBackend: string;
  metadataBackend: string;
  embeddingProvider: string;
}
