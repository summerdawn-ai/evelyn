---
description: "Use when running shell commands or local tools from the agent."
---

# Running shell commands

- DO use a command timeout and keep `initial_wait` at 30 seconds for shell commands that should finish quickly. Do not use long waits for quick commands.
- DO stop a shell that still looks stuck after the first read instead of waiting again.
