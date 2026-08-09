---
description: "Use when adding or adjusting logging in code."
---

# Logging

- DO add logging at orchestration and runtime boundaries where someone running or troubleshooting the system needs to understand what the code is doing. Avoid adding logging to pure helper logic that has no meaningful runtime story to tell.
  - Use **Error** logging for failures and exceptions that are being handled at that boundary.
  - Use **Warning** logging for recoverable problems, skips, fallbacks, retries, partial failures, and other notable situations where execution continues but attention may be needed.
  - Use **Information** logging to show the main flow of meaningful operations, especially starts, completions, major phase changes, and progress through long-running or batch work.
  - Use **Debug** logging sparingly for detailed diagnostic context that is useful during investigation but too noisy for normal runs.

## Log messages

- Write each message template as one complete, natural-language sentence that states the event first and expresses relevant runtime values in natural-language clauses.
- Use one named, PascalCase placeholder for each relevant value, and pass values as structured logging arguments. Keep property names stable and use domain-specific names such as `RunId`, `Resource`, `PageCount`, `ItemCount`, `State`, and `Duration`.
- There is no fixed placeholder limit. If several values describe one cohesive event, keep them in one sentence and group related values with commas and “and”:

  ```csharp
  logger.LogInformation(
      "Completed {Mode} import of {Resource} for run {RunId} with {PageCount} page(s) and {ItemCount} item(s), skipped {EmptyPageCount} empty page(s), retried {RetryCount} request(s), and ended in state {State} after {Duration}.",
      mode, resource, runId, pageCount, itemCount, emptyPageCount, retryCount, state, duration);
  ```

- If values represent separate diagnostic concerns, emit separate events: keep the concise operational outcome at `Information` and put detailed investigation context at `Debug`:

  ```csharp
  logger.LogInformation(
      "Completed import run {RunId} for {Resource} with {PageCount} page(s) and {ItemCount} item(s).",
      runId, resource, pageCount, itemCount);

  logger.LogDebug(
      "Import run {RunId} used continuation {ContinuationToken}, filter {Filter}, selection {Select}, and range from {StartUtc} to {EndUtc}.",
      runId, continuationToken, filter, select, startUtc, endUtc);
  ```

- Do not use string interpolation, positional placeholders, JSON or dictionary suffixes, `ToString()` output, or literal `key=value` and `key:value` fragments to carry additional values. Do not serialize a complex object merely to append it; log its stable, useful fields individually.
- For this repository, use direct `ILogger` extension methods without scopes, source-generated logging methods, or event IDs.
