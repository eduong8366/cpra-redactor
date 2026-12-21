# ADR 0003: Language-model abstraction and safeguards

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
Deterministic rules (regular expressions plus validators) reliably find fixed-format items such as Social Security numbers, phone numbers and email addresses. They cannot tell whether "Jordan Lee" is a private resident or the city manager acting in an official role, or whether a sentence mentions a medical condition. A language model can make those context-dependent suggestions. Models and providers change quickly, though, and model output can be malformed, slow or simply wrong.

## Decision
- Detection code depends on our own `IContextualDetector` interface, implemented on top of **Microsoft.Extensions.AI `IChatClient`**, the standard .NET abstraction for chat models.
- Providers:
  - **Azure OpenAI**, for evaluation and the hosted demo.
  - **Ollama**, for free local development.
  - **Fake**, a deterministic provider driven by fixtures, for tests.
- The model must return structured JSON (category, exact text, short reason, confidence) under a strict JSON schema. The response is validated again in code. Every returned span must be found in the source text, or it is rejected as "unlocatable".
- Resilience: a per-call timeout, retries with backoff that honor `Retry-After`, a circuit breaker, and one repair retry for malformed JSON. If a chunk still fails, the document is flagged **"AI detection incomplete: review manually"**. Failures are never silent.
- Cost controls: rules run first, a small model is used, results are cached by chunk hash, prompt version and model, and per-document and daily token budgets are enforced in code.

## Principle
**The AI suggests; a person decides.** No suggestion takes effect without an explicit human accept, and nothing is released without supervisor approval. This follows the City of Sacramento's requirement that generative-AI output be reviewed by a person. The application does not give legal advice.

## Consequences
- The provider can be swapped without touching detection, review or export code.
- The evaluation harness can run the same pipeline against any provider and compare the results.
