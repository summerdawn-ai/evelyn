# Summerdawn.Evelyn.Dashboard

Blazor WebAssembly chat interface for Evelyn. Sends questions to the API and renders the markdown-formatted responses.

## Overview

The Dashboard is a purely client-side Blazor WebAssembly app. It has no server-side logic of its own; all API communication goes through `EvelynApiClient` in `Services/`, which posts natural-language questions to the Evelyn API and renders the markdown-formatted responses using Markdig.

### Project Structure

```text
Summerdawn.Evelyn.Dashboard/
├── Components/    # Blazor components and pages
├── Services/      # EvelynApiClient — the only coupling point to the API
├── Program.cs     # Application entry point and service registration
└── wwwroot/       # Static assets
```

### Key Technologies

- **.NET 10** — target framework
- **Blazor WebAssembly** — client-side UI framework
- **Markdig** — markdown rendering for agent responses

## Configuration

| Key | Default | Description |
|---|---|---|
| `Api:BaseUrl` | *(host base address)* | Base URL of the Evelyn API. Set this when the API runs on a different host or port. |

By default the Dashboard sends requests back to its own host base address, which works when the API and Dashboard share a host. Set `Api:BaseUrl` in `appsettings.json` to point at a separate API instance.

## Usage

Start the API first, then the Dashboard:

```bash
dotnet run --project src/Summerdawn.Evelyn.Api
dotnet run --project src/Summerdawn.Evelyn.Dashboard
```

Open the URL printed to the console. Type a question in the chat input and press **Ctrl+Enter** or **Shift+Enter** to send. A response confirms the full stack — Blazor → `QueryService` → `AIAgentFactory` → OpenRouter → SQLite — is working end to end.

## Development

- `EvelynApiClient` in `Services/` is the only coupling point to the API. All API communication goes through it.
- The Dashboard is purely client-side; do not add server-side logic here.
