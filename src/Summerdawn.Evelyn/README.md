# Summerdawn.Evelyn

Core library containing Evelyn's business logic: query, ingest orchestration, enrichment
services, agent definitions, and DI registration. All other projects depend on this library; it
has no knowledge of ASP.NET Core or Blazor.

## Structure

```
Summerdawn.Evelyn/
├── Agents/                      # AI agent factory, embedded agent config, and prompts
├── Configuration/               # EvelynOptions and related config types
├── DependencyInjection/         # AddEvelynServices, AddEvelynIngestServices
├── Ingest/
│   ├── LinkedIn/                # LinkedIn downloader/importer
│   └── Microsoft/               # Microsoft Graph downloader/importer
└── Services/
    ├── QueryService.cs
    ├── EnrichmentBuildService.cs
    ├── InteractionEnrichmentService.cs
    └── LinkedInProfileEnrichmentService.cs
```

## Key types

| Type | Description |
|---|---|
| `QueryService` | Executes a natural-language question against the clean database. Builds schema context, creates an agent via `AIAgentFactory`, and returns the response. |
| `AIAgentFactory` | Creates and configures Microsoft Agent Framework agents from embedded `Agents\agents.json` definitions. |
| `IngestImportService` | Orchestrates ingest from Microsoft Graph and LinkedIn into `raw.db`. |
| `ImportOrchestrator` | Coordinates ingest runs end to end, persisting progress for resumable imports. |
| `EnrichmentBuildService` | Rebuilds the deterministic clean projection by reading `raw.db` and replacing the relevant clean tables in one repository-backed batch. |
| `InteractionEnrichmentService` | Runs the `interaction-enrichment` agent over clean interactions and stores summaries/topic tags back into `clean.db`. |
| `LinkedInProfileEnrichmentService` | Fetches public LinkedIn profile data and upserts it into `public_linkedin_profiles`. |
| `AddEvelynServices` | Registers query, ingest, and enrichment services plus the clean database repository. |
| `AddEvelynIngestServices` | Registers ingest services and the raw database repository. |

## Configuration

All settings live under the `Evelyn` key and are bound to `EvelynOptions`:

| Key | Default | Description |
|---|---|---|
| `Evelyn:DatabasePath` | `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\clean.db` | Path to the enriched query database (`clean.db`) |
| `Evelyn:Enrichment:RawDatabasePath` | `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\raw.db` | Path to the raw ingest database used by deterministic enrichment |
| `Evelyn:Agent:BaseUrl` | `https://openrouter.ai/api/v1` | Base URL for the AI agent endpoint |
| `Evelyn:Agent:ApiKey` | *(none)* | API key; falls back to `OPENROUTER_API_KEY` |
| `Evelyn:Agent:ApiKeyEnvironmentVariable` | `OPENROUTER_API_KEY` | Environment variable to read the agent API key from |
| `Evelyn:Enrichment:LinkedInProfiles:BaseUrl` | `https://linkdapi.com/api/v1` | Base URL for public LinkedIn profile enrichment |
| `Evelyn:Enrichment:LinkedInProfiles:ApiKey` | *(none)* | API key for public LinkedIn profile enrichment |
| `Evelyn:Enrichment:LinkedInProfiles:ApiKeyEnvironmentVariable` | `LINKDAPI_KEY` | Environment variable for the LinkedIn profile API key |

Local overrides go in `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json` and are loaded
automatically.

For backward compatibility, `AddEvelynServices` also bridges:

- `OpenRouter:ApiKey` -> `Evelyn:Agent:ApiKey`
- `LinkdApi:ApiKey` -> `Evelyn:Enrichment:LinkedInProfiles:ApiKey`

## Ingest

The dev harness surfaces the core ingest flows as:

- `download-microsoft`
- `import-microsoft`
- `download-linkedin`
- `import-linkedin`

`LinkedInDownloader` handles the Member Data Portability API's non-standard pagination behaviour
— see that class's XML docs for the details.

## Enrichment

The enrichment pipeline is split into three services:

1. `EnrichmentBuildService` reads raw contacts, emails, calendar events, LinkedIn connections,
   and LinkedIn messages from `raw.db`, matches them deterministically, and replaces the clean
   projection tables in `clean.db`.
2. `InteractionEnrichmentService` uses the embedded `interaction-enrichment` agent definition in
   `Agents\agents.json` plus `Agents\interaction-enrichment-system-prompt.md` to generate
   recognizable summaries and reusable topic tags.
3. `LinkedInProfileEnrichmentService` fetches public-profile data for contacts with LinkedIn
   profile identities and stores the normalized result in `public_linkedin_profiles`.

The dev harness exposes these stages as:

- `build-enrichment`
- `enrich-interactions`
- `enrich-linkedin-profiles`

## Dependencies

- **Summerdawn.Evelyn.Database** — `IEvelynRawRepository`, `IEvelynCleanRepository`
- **Microsoft.Agents.AI / Microsoft.Agents.AI.OpenAI** — AI agent framework
- **Microsoft.Graph** — Microsoft Graph client for ingest
