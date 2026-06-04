---
description: "Use when creating, moving, renaming, or refactoring C# types and folders."
applyTo: "**/*.cs"
---

# C# files

- DO keep each top-level C# type in its own file, name the file after the top-level type it contains, use StyleCop-style curly-brace file names for generic types such as `MyType{T}.cs` or `MyType{T1,T2}.cs`, and use nested types for tightly-coupled detail types when that avoids cluttering the folder with implementation-detail files.
- DO group a set of related files in a separate non-namespace subfolder if they would otherwise be mixed into a broader folder and become hard to navigate by name.
