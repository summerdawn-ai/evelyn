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
├── Query/                        # QueryService and query orchestration
├── Ingest/
│   ├── LinkedIn/                # LinkedIn downloader/importer
│   └── Microsoft/               # Microsoft Graph downloader/importer
├── Convert/                     # Stage-two raw-to-derived conversion
└── Enrich/                      # Stage-three enrichment orchestration
```

## Key namespaces

### Agents

The `Agents` namespace contains the agent-facing infrastructure rather than business workflow logic.
`AIAgentFactory` reads the embedded `Agents\agents.json` definitions, wires them up through
Microsoft Agent Framework, and gives the rest of the core library a stable way to create named
agents such as the interaction-enrichment worker.

### Ingest

The `Ingest` namespace owns the raw-data acquisition pipeline. `ImportOrchestrator` coordinates a
complete ingest run, while source-specific import services and downloaders handle Microsoft Graph
and LinkedIn data acquisition, normalization, progress tracking, and persistence into `raw.db`.
This stage stops at raw storage; it does not build derived contacts or interactions.

### Convert

The `Convert` namespace is the deterministic stage-two pipeline that turns raw data into derived
contacts, participations, and interactions inside `derived.db`.

`ConvertService` is the stage orchestrator. It loads a raw snapshot, converts source contacts,
builds deterministic contact-seed interactions, initializes the shared contact manager, converts
emails / LinkedIn conversations / calendar events into interaction records, checks that all
participation links point at known contacts, and then persists the result.

The convert actors are intentionally small and specialized:

- `ContactConverter` turns Outlook contacts and LinkedIn connections into
  `ContactRecordWithIdentities`.
- `ContactSeedInteractionBuilder` creates the synthetic `OutlookContactCreated` and
  `LinkedInConnectionCreated` interactions from those converted contacts.
- `ContactManager`, `ContactComparer`, and `ContactLookupIndex` provide the shared lookup and
  resolve-or-create behavior used by the interaction converters.
- `EmailConversationSplitter` and `LinkedInConversationSplitter` split raw message streams into
  conversation windows using the deterministic gap rules.
- `EmailInteractionConverter`, `LinkedInInteractionConverter`, and `EventInteractionConverter`
  convert those source-specific inputs into `InteractionRecordWithParticipations`.
- `ConvertHeuristics` and `DerivedProcessingStates` hold shared deterministic rules and workflow
  labels used across the stage.

### Query

The `Query` namespace contains the query-agent orchestration.
`QueryService` executes natural-language questions against the derived query database.

### DependencyInjection

`AddEvelynServices` registers the core query, convert, enrich, and supporting database services.
`AddEvelynIngestServices` registers the raw-ingest pipeline and its repository dependencies.

## Configuration

All settings live under the `Evelyn` key and are bound to `EvelynOptions`:

| Key | Default | Description |
|---|---|---|
| `Evelyn:DatabasePath` | `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\clean.db` | Host database path used by the raw snapshot loader |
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

The active enrichment pipeline lives in `Convert/` and `Enrich/`. `ConvertService` builds the
derived contact and interaction graph from the raw snapshot, and `EnrichService` orchestrates the
LLM-based interaction and contact enrichment passes on top of that derived graph.

## Dependencies

- **Summerdawn.Evelyn.Database** — `IEvelynRawRepository`, `IEvelynDerivedRepository`, `IEvelynSharedRepository`
- **Microsoft.Agents.AI / Microsoft.Agents.AI.OpenAI** — AI agent framework
- **Microsoft.Graph** — Microsoft Graph client for ingest
