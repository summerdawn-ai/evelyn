---
description: "Use when writing or editing C# code and C# style guidance matters."
applyTo: "**/*.cs"
---

# C# Style

- DO NOT add null checks to (constructor and other) arguments UNLESS the code is in reusable library in a public repository OR packaged and published as a NuGet package.
- DO NOT create private fields just to hold constructor arguments unless there's a specific need (e.g. `foo = foo.Validated()`). With primary constructors, the parameter is directly accessible throughout the class.
- DO NOT use fully qualified type names with their full namespaces by default. Prefer a normal `using` and the short type name, but it is fine to use a fully or partially qualified name sparingly for local disambiguation when that is clearer than adding a one-off alias. For example, prefer `[JsonIgnore]` with `using System.Text.Json.Serialization;`, but `System.Convert.ChangeType(...)` is fine if it avoids an unnecessary alias in a `Convert` namespace.
- DO keep method calls, constructors, and method declarations on one line whenever they fit comfortably and stay under roughly 160 characters. DO wrap arguments or parameters only when keeping them on one line would exceed roughly 160 characters, or would become genuinely hard to read because of substantial nested lambdas, object initializers, or similar complexity. DO NOT put each parameter or argument on its own line by default. DO NOT split a declaration or call across multiple lines when the same code would fit clearly on one line. DO treat unnecessary line-by-line parameter formatting as a style error and rewrite it back to a single line before finishing.

  So altogether, DO NOT this:
  
  ```csharp
  public class CommandFactory
  {
      private readonly IAuthenticationService _authService;
      private readonly IVibeApiClient _apiClient;
  
      public CommandFactory(IAuthenticationService authService, IVibeApiClient apiClient)
      {
          _authService = authService ?? throw new ArgumentNullException(nameof(authService));
          _apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
      }

      private async Task SaveContactEnrichmentAsync(
          ContactEntity contact,
          string? summary,
          IReadOnlyList<string> topics,
          DateTimeOffset timestampUtc,
          string? correlationId,
          bool updateExistingLinks,
          CancellationToken cancellationToken)
      {
          var result = await _apiClient.SaveAsync(
              contact,
              summary,
              topics,
              timestampUtc,
              correlationId,
              updateExistingLinks,
              cancellationToken);
      }
  ```
  
  DO this:

  ```csharp
  public class CommandFactory(IAuthenticationService authService, IVibeApiClient apiClient)
  {
      private async Task SaveContactEnrichmentAsync(ContactEntity contact, string? summary, IReadOnlyList<string> topics, DateTimeOffset timestampUtc,
          string? correlationId, bool updateExistingLinks, CancellationToken cancellationToken)
      {
          var result = await apiClient.SaveAsync(contact, summary, topics, timestampUtc, correlationId, updateExistingLinks, cancellationToken);
      }
  }
  ```
