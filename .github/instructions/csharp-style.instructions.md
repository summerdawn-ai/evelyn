---
description: "Use when writing or editing C# code and C# style guidance matters."
applyTo: "**/*.cs"
---

# C# Style

- DO NOT add null checks to (constructor and other) arguments UNLESS the code is in reusable library in a public repository OR packaged and published as a NuGet package.
- DO NOT create private fields just to hold constructor arguments unless there's a specific need (e.g. `foo = foo.Validated()`). With primary constructors, the parameter is directly accessible throughout the class.
- DO NOT use fully qualified type names with their full namespaces by default. Prefer a normal `using` and the short type name, but it is fine to use a fully or partially qualified name sparingly for local disambiguation when that is clearer than adding a one-off alias. For example, prefer `[JsonIgnore]` with `using System.Text.Json.Serialization;`, but `System.Convert.ChangeType(...)` is fine if it avoids an unnecessary alias in a `Convert` namespace.
- DO prefer keeping method calls, constructors, and method declarations on one line when they remain readable. Do not wrap parameters or arguments onto separate lines prematurely. Only wrap when the line would exceed roughly 160 characters or when wrapping clearly improves readability.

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
      // ...
  }
  ```
  
  DO this:

  ```csharp
  public class CommandFactory(IAuthenticationService authService, IVibeApiClient apiClient)
  {
      // ...
  }
  ```
