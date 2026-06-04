---
description: "Use when adding or adjusting logging in code."
---

# Logging

- DO add logging at orchestration and runtime boundaries where someone running or troubleshooting the system needs to understand what the code is doing. Avoid adding logging to pure helper logic that has no meaningful runtime story to tell.
  - Use **Error** logging for failures and exceptions that are being handled at that boundary.
  - Use **Warning** logging for recoverable problems, skips, fallbacks, retries, partial failures, and other notable situations where execution continues but attention may be needed.
  - Use **Information** logging to show the main flow of meaningful operations, especially starts, completions, major phase changes, and progress through long-running or batch work.
  - Use **Debug** logging sparingly for detailed diagnostic context that is useful during investigation but too noisy for normal runs.
