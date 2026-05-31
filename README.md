# Evelyn

Evelyn is an ambient, agent-native relationship intelligence layer — passively enriching your relationship graph from LinkedIn, email, calendars, and contacts, then making it queryable through natural language. The name is a reference to John Evelyn, the famous English diarist.

For background on goals, capabilities, and the competitive landscape see [docs/VISION.md](docs/VISION.md). For concrete end-user scenarios see [docs/USECASES.md](docs/USECASES.md). The enrichment pipeline from raw ingest to queryable graph is described in [docs/PIPELINE.md](docs/PIPELINE.md).

## Repository structure

```
src/
  Summerdawn.Evelyn/               # Core library — services, ingest, agent
  Summerdawn.Evelyn.Database/      # SQLite database definitions (raw + clean)
  Summerdawn.Evelyn.Api/           # ASP.NET Core host — POST /api/query
  Summerdawn.Evelyn.Dashboard/     # Blazor WASM chat interface
  Summerdawn.Evelyn.DevHarness/    # CLI dev tool — evelyn-dev
tools/
  download-linkedin/               # LinkedIn DMA snapshot downloader
  import-graph/                    # Microsoft Graph importer (email, calendar, contacts)
docs/                              # Background reference: VISION, PIPELINE, USECASES
```

Each project has its own README with structure, key types, configuration, and development notes.

## Development

### Prerequisites

- .NET 10 SDK
- An [OpenRouter](https://openrouter.ai) API key (or any compatible OpenAI-API endpoint)

### Build

```bash
dotnet build src/
```

### Local data directory

All per-user runtime data lives in `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\`:

| File | Purpose |
|---|---|
| `raw.db` | Raw ingest database (contacts, emails, calendar, LinkedIn) |
| `clean.db` | Enriched query database used by the agent |
| `appsettings.json` | Local configuration overrides (API keys, endpoint, etc.) |

### Configuration and API keys

Both the API and the DevHarness automatically load `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json` as the first configuration source. Place API keys and setting overrides there without touching any file tracked by Git.

A minimal `appsettings.json` for running against OpenRouter looks like:

```json
{
  "Evelyn": {
    "Agent": {
      "ApiKey": "sk-or-..."
    }
  }
}
```

Alternatively, set the `OPENROUTER_API_KEY` environment variable — the configuration chain falls back to it automatically.

| Config key | Default | Description |
|---|---|---|
| `Evelyn:DatabasePath` | `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\clean.db` | Path to the enriched query database |
| `Evelyn:Agent:BaseUrl` | `https://openrouter.ai/api/v1` | Base URL for the AI agent endpoint |
| `Evelyn:Agent:ApiKey` | *(none)* | API key; falls back to `OPENROUTER_API_KEY` env var |

### Running the DevHarness

```bash
dotnet run --project src/Summerdawn.Evelyn.DevHarness
```

Type a natural-language question at the prompt and press Enter. See [`src/Summerdawn.Evelyn.DevHarness/README.md`](src/Summerdawn.Evelyn.DevHarness/README.md) for all available commands.

### Running the API

```bash
dotnet run --project src/Summerdawn.Evelyn.Api
```

### Running the Dashboard

```bash
dotnet run --project src/Summerdawn.Evelyn.Dashboard
```

Start the API first, then the Dashboard. Open the URL printed to the console and enter a question.

## Design decisions

Significant design decisions and their rationale are recorded in [`NOTES.md`](NOTES.md).
