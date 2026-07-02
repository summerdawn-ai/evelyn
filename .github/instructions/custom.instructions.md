---
description: "Use always because it contains repository-specific items for this repository."
---

# Repo-Specific

- DO use the `sqlite3` CLI tool to query local SQLite databases.
- DO treat `Raw\migrations.json`, `Derived\migrations.json`, and `Shared\migrations.json` as production-migration manifests, not default development checklists. Update or add database migrations only when the user explicitly asks for a production migration, not automatically for every schema change.
- DO NOT add runtime database schema checks, compatibility code, auto-migration logic, or fallback handling for older schemas unless the user explicitly asks for that behavior.
