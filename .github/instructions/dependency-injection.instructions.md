---
description: "Use when composing services, registering dependencies, or wiring configuration in C# code."
applyTo: "**/*.cs"
---

# Dependency Injection

- DO compose behavior through dependency injection, but keep pure stateless helper logic static. Do not create new service, client, repository, or other collaboration objects inside a service when those collaborators can be wired at the composition root instead. Prefer keeping helper types static if they have no real dependencies, scoped behavior, or internal logging needs, so that we do not have to register and inject them.
- DO apply configuration at registration time whenever possible instead of injecting raw configuration values or broad root options side by side with clients and services. Keep path resolution, credentials, HTTP client setup, and other environment-specific wiring in the composition root. If a service truly needs injected configuration, use a dedicated `IOptions<TOptions>` type scoped to that service rather than primitives or a whole application-wide options object.
