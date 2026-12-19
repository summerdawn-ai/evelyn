---
description: "Use when creating, moving, renaming, or refactoring C# types, files, and folders, or deciding member visibility."
applyTo: "**/*.cs"
---

# C# Types and Files

- DO default types to `internal` and their caller-facing members to `public`, keeping implementation details `private`. Use `public` types for intentional supported APIs, cross-assembly contracts, extension points, or framework requirements, and `internal` members for assembly-only access; use `InternalsVisibleTo` where test projects need access to internal types or members.
- DO keep each top-level C# type in its own file, name the file after the top-level type it contains, use StyleCop-style curly-brace file names for generic types such as `MyType{T}.cs` or `MyType{T1,T2}.cs`, and use nested types for tightly-coupled detail types when that avoids cluttering the folder with implementation-detail files.
- DO use namespaces to separate distinct concerns. Group lots of related supporting files of a common kind in subfolders for easier navigation (e.g. `Commands/Handlers`, `Federation/Models`, `Services/Helpers`), retaining the parent namespace.
- DO match the namespace convention of neighboring files when adding a type to an existing folder; inspect their namespaces rather than assuming the folder name is a namespace.
