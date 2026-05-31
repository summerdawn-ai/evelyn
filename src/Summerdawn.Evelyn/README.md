# Summerdawn.Evelyn

Core library containing all business logic: the query agent, ingest orchestration, and service registration. All other projects depend on this library; it has no knowledge of ASP.NET Core or Blazor.

## Structure

```
Summerdawn.Evelyn/
├── Agents/                      # AI agent factory and prompt definitions
├── Configuration/               # EvelynOptions and related config types
├── DependencyInjection/         # AddEvelynServices, AddEvelynIngestServices
├── Ingest/
│   ├── LinkedIn/                # LinkedInDownloader, LinkedInImporter
│   └── Microsoft/               # Microsoft Graph importers (email, calendar, contacts)
└── Services/
    └── QueryService.cs          # Entry point for natural-language queries
```

## Key types

| Type | Description |
|---|---|
| `QueryService` | Executes a natural-language question against the clean database. Builds the SQL schema context, creates an agent via `AIAgentFactory`, and returns the agent's response. |
| `AIAgentFactory` | Creates and configures the Microsoft Agent Framework agent, including tool definitions for SQL query execution against `clean.db`. |
| `IngestImportService` | Orchestrates ingest from Microsoft Graph (email, calendar, contacts) and writes raw data to `raw.db`. |
| `ImportOrchestrator` | Coordinates ingest runs end to end, persisting progress for resumable imports. |
| `AddEvelynServices` | Extension method on `IServiceCollection`. Registers `QueryService`, `AIAgentFactory`, and the clean database repository. Reads configuration from `EvelynOptions`. |
| `AddEvelynIngestServices` | Extension method on `IServiceCollection`. Registers ingest services and the raw database repository. |

## Configuration

All settings live under the `Evelyn` key and are bound to `EvelynOptions`:

| Key | Default | Description |
|---|---|---|
| `Evelyn:DatabasePath` | `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\clean.db` | Path to the enriched query database (`clean.db`) |
| `Evelyn:Agent:BaseUrl` | `https://openrouter.ai/api/v1` | Base URL for the AI agent endpoint |
| `Evelyn:Agent:ApiKey` | *(none)* | API key; falls back to `OPENROUTER_API_KEY` env var |
| `Evelyn:Agent:ApiKeyEnvironmentVariable` | `OPENROUTER_API_KEY` | Environment variable to read the API key from |

Local overrides go in `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json` — loaded automatically, not tracked by Git.

## Ingest

### Microsoft Graph (email, calendar, contacts)

Imports are performed against the Microsoft Graph API using the `import-graph` tool in `tools/`. The tool writes directly to `raw.db`; no additional configuration beyond an access token is required.

### LinkedIn

LinkedIn connections and inbox messages are downloaded using the `download-linkedin` tool in `tools/`, which calls the LinkedIn Member Data Portability API and saves raw JSON page files to disk. The `LinkedInImporter` then reads those files and writes them into `raw.db`.

`LinkedInDownloader` handles the API's non-standard pagination behaviour — see the XML documentation on that class for the full explanation of how LinkedIn pagination works and how the downloader navigates it reliably.

## Dependencies

- **Summerdawn.Evelyn.Database** — `IEvelynRawRepository`, `IEvelynCleanRepository`
- **Microsoft.Agents.AI / Microsoft.Agents.AI.OpenAI** — AI agent framework
- **Microsoft.Graph** — Microsoft Graph client for ingest
