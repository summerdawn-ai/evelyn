---
description: "Use when composing services, registering dependencies, or wiring configuration in C# code."
applyTo: "**/*.cs"
---

# Dependency Injection

- DO compose behavior through dependency injection, but keep pure stateless helper logic static. Do not create new service, client, repository, or other collaboration objects inside a service when those collaborators can be wired at the composition root instead. Prefer keeping helper types static if they have no real dependencies, scoped behavior, or internal logging needs, so that we do not have to register and inject them.
- DO apply configuration at registration time whenever possible. Keep path resolution, credentials, HTTP client setup, and other environment-specific wiring in the composition root.

## Configuration

- DO distinguish between options, definitions, and sections for types that carry settings or describe configured components, and implement them as bindable classes with public getters and setters:
  - `*Options` control a component's or operation's behavior and belong beside their consuming types, whether supplied directly or through `IOptions<T>`; keep them scoped to that consumer rather than injecting primitives or broad application-wide settings. Always use `*Options` for types bound and injected as `IOptions<T>`.
  - `*Definition` types are descriptive data carriers for things to construct or resolve and belong beside the feature that interprets them.
  - `*Section` types represent configuration layouts read from `IConfiguration` during composition and are public so callers can bind the documented settings independently. Sections may contain other sections, definitions, or options. Keep them in the reading project's `Configuration` folder.
