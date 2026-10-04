# Summerdawn.Evelyn.Server

Command-line server and tool for running and operating Evelyn.

## Overview

A command-line interface that hosts Evelyn API and dashboard, runs the pipeline, and provides setup and management functionality.

### Key Technologies

- **.NET 10** — target framework
- **DotMake.CommandLine** — attribute-based command-line parsing and invocation

### Project Structure

```text
Summerdawn.Evelyn.Server/
├── Commands/           # commands
│   ├── Configuration/  # config commands
│   ├── Pipeline/       # import and refinement commands
│   └── Handlers/       # command orchestration
├── DependencyInjection/ # service-provider and web-host setup
├── Helpers/             # configuration, interval, and port helpers
├── Hosting/             # hosting support
├── Program.cs           # application entry point
└── ServerFeatures.cs    # API and dashboard feature selection
```

## Getting Started

1. Install or build the standalone `evelyn` executable.
2. Create Evelyn's local data directory. These are the supported initialization commands:

   ```bash
   # Use the default local application-data directory.
   evelyn init

   # Use a specific local data directory.
   evelyn init --directory /path/to/EvelynData
   ```

   `init` creates the four databases and an `appsettings.json` without overwriting existing files. When you provide `--directory`, pass that directory's `appsettings.json` to subsequent commands with `--settings`.

     > Note: Evelyn uses SQLite [write-ahead logging](https://www.sqlite.org/wal.html) for data storage, which does not support network shares, so do not place the data directory on a NAS or network-mounted filesystem.

3. Configure the source connectors and the default agent provider using credentials as described in [Authorization](#authorization).
4. Set an API key for Evelyn's hosted user-facing endpoints:

   ```bash
   evelyn config auth update --mode ApiKey --api-key "<server-api-key>"
   ```
5. Start Evelyn:

   ```bash
   evelyn run
   ```
6. Optionally install and run [cloudflared](https://github.com/cloudflare/cloudflared) in a second terminal to tunnel the local endpoint to an internet-accessible URL:

   ```bash
   cloudflared tunnel --url http://localhost:5002
   ```

   If the server reports a different listening port, use that port in the tunnel URL.

7. Open the Dashboard at the URL printed by Evelyn, or at the URL printed by `cloudflared` when tunneling. If API-key authentication is enabled, the Dashboard prompts for the configured API key.

See [Usage](#usage) for all command groups and [Configuration](#configuration) for the complete settings reference.

## Installation

### As a Standalone Binary

Download the platform-specific, self-contained binary for your operating system and architecture from [Evelyn's GitHub Releases](https://github.com/summerdawn-ai/evelyn/releases). Supported platforms are Windows (x64 and ARM64) and Linux (x64 and ARM64). These standalone binaries do not require a separate .NET runtime installation.

### In a Docker Compose project

You can use the following sample [Docker Compose](https://docs.docker.com/compose/) files to run Evelyn in Docker.

They assume that the Evelyn binary is in `./bin` and data files in `./data` in the Docker Compose project folder, and require you to have Evelyn initialized and configured beforehand.

#### Evelyn without Cloudflared

```yaml
name: evelyn

services:
  evelyn:
    image: mcr.microsoft.com/dotnet/runtime-deps:10.0-noble
    platform: linux/amd64
    container_name: evelyn
    init: true
    restart: unless-stopped
    network_mode: host
    entrypoint: ["/evelyn/bin/evelyn"]
    command: ["run", "--port", "5002", "--settings", "/evelyn/data/appsettings.json"]
    environment:
      Evelyn__DataDirectory: /evelyn/data
    volumes:
      - ./bin:/evelyn/bin:ro
      - ./data:/evelyn/data
```

#### Evelyn with Cloudflared

```yaml
name: evelyn

services:
  evelyn:
    image: mcr.microsoft.com/dotnet/runtime-deps:10.0-noble
    platform: linux/amd64
    container_name: evelyn
    init: true
    restart: unless-stopped
    entrypoint: ["/evelyn/bin/evelyn"]
    command: ["run", "--port", "5002", "--settings", "/evelyn/data/appsettings.json"]
    environment:
      Evelyn__DataDirectory: /evelyn/data
    volumes:
      - ./bin:/evelyn/bin:ro
      - ./data:/evelyn/data

  cloudflared:
    image: cloudflare/cloudflared:latest
    container_name: evelyn-cloudflared
    restart: unless-stopped
    network_mode: "service:evelyn"
    depends_on:
      - evelyn
    command: ["tunnel", "--url", "http://localhost:5002"]
```

## Usage

Evelyn provides the following command groups:

### Init

Use `init` to initialize the default local data directory, including missing databases and a minimal settings file:

```bash
evelyn init
evelyn init --directory /path/to/EvelynData
```

When initialization uses `--directory`, supply that directory's `appsettings.json` to subsequent commands with `--settings`, for example:

```bash
evelyn serve --settings /path/to/EvelynData/appsettings.json
```

### Config

Use `config` to manage the Evelyn settings file:

```bash
# Add a provider
evelyn config provider add Default --type chat --base-url https://openrouter.ai/api/v1 --api-key "<secret>"

# Add a connector
evelyn config connector add microsoft --user-id mailbox@example.com --credential CredentialType:ClientSecretCredential "TenantId:<tenant>" "ClientId:<client>" "ClientSecret:<secret>"

# Update a connector
evelyn config connector update linkedin --access-token "<secret>" --resources Inbox --interactionMaxAge 2021-01-01T00:00:00Z

# Update user settings
evelyn config user update --email-addresses me@example.com %@example.com --names "Example User"

# Set an API key for the Evelyn API and dashboard
evelyn config auth update --mode ApiKey --api-key "<secret>"
```

Provider, agent, and connector resources support `list`, `show`, `add`, `update`, and `remove` as applicable. Agent roles also support `add` and `remove` so a no-default-settings deployment can define its own roles. Provider and connector `show` and `list` redact API keys, access tokens, and credential values.

Configuration mutations use the default local application-data settings file unless one `--settings <path>` argument identifies another file. Mutating commands reject more than one `--settings` value.

### Health

Use `health` to verify configured providers and connectors without importing or changing data:

```bash
# Check everything
evelyn health

# Check a specific configuration
evelyn health provider Foundry
evelyn health connector microsoft
evelyn health agent pipeline
```

Missing optional connectors are reported as not configured during aggregate health checks. A named health check fails when its target is absent, incomplete, or cannot authenticate.

### Pipeline

Use `import` to import pending data from configured connectors:

```bash
evelyn import
evelyn import --once
evelyn import --connector Microsoft --interval PT12H
```

By default, `import` repeats every 15 minutes. Supply `--interval` to change the cadence, `--once` to run only one pass, or `--full` for one full pass without an incremental baseline.

Use `refine` to run refinement for unrefined imported data:

```bash
evelyn refine
evelyn refine --once
evelyn refine --interval PT12H
```

By default, `refine` repeats every 15 minutes. Supply `--interval` to change the cadence, or `--once` to run only one pass.

### Serve

Use `serve` to serve the Evelyn API and dashboard:

```bash
# Serve API and dashboard
evelyn serve

# Serve only API or only dashboard
evelyn serve api --port 1234
evelyn serve dashboard --api http://localhost:1234/
```

The server starts at port `5002` and selects the next available port when no `--port` is supplied. An explicit port fails if it is already in use.

`serve` serves the dashboard and API from the same origin, so the dashboard uses relative API URLs and remains compatible with reverse proxies and Cloudflared tunnels. `serve dashboard` requires `--api` because its API is hosted by a separate process.

### Run

Use `run` to serve the API and dashboard while continuously running the pipeline:

```bash
evelyn run
```

Like `serve`, `run` starts at port `5002` and selects the next available port when no `--port` is supplied, and the pipeline repeats every 15 minutes by default; supply `--interval` to change the cadence.

### Ask

Use `ask` to ask the local assistant, or continue a conversation using the ID in the logged response:

```bash
evelyn ask "Who did I meet last week?"
evelyn ask "What else happened then?" --conversation-id "conv_..."
```

To ask a designated remote Evelyn instance, set the remote A2A endpoint and authentication in the same session and use `--remote`:

```bash
export Evelyn__Remote__Endpoint="https://evelyn.example/api/a2a"
export Evelyn__Remote__Authentication__Mode=ApiKey
export Evelyn__Remote__Authentication__ApiKey="<remote-api-key>"

evelyn ask "Who knows Sam?" --remote
```

To ask an already configured federation peer, refer to it by name using `--peer`. The peer must be configured locally and accessible at its federation A2A endpoint:

```bash
evelyn ask "Who works in AI?" --peer Nathan
```

### Common Flags

Common flags for some or all commands include:

- `--help`: Show help for a command or command group.
- `--settings`: The path to any additional configuration JSON file(s) to use.
- `--verbose` enables more detailed logging. See [Verbose Logging](#verbose-logging) for the logging configuration it applies.

## Authorization

Evelyn uses connection-specific application credentials to connect to external providers and connectors.

### Microsoft

Create a custom Microsoft Entra app and grant Microsoft Graph **application** permissions with admin consent:

- `Contacts.Read` to import contacts
- `Mail.Read` to import messages
- `Calendars.Read` to import calendar events

Configure Evelyn with the mailbox user ID and an application credential, such as a service principal's tenant ID, client ID, and client secret. See Microsoft's [Graph permissions reference](https://learn.microsoft.com/en-us/graph/permissions-reference) and [app registration guide](https://learn.microsoft.com/en-us/entra/identity-platform/quickstart-register-app) for the provider setup details.

### LinkedIn

Create a LinkedIn developer app with access to the Member Data Portability API and obtain the long-lived access token for the account being imported (the current workflow's "permanent token"). Evelyn expects that token in configuration and does not perform the LinkedIn authorization or token-renewal flow, so any token expiration or revocation must be handled manually.

### Apify

Apify is optional. If using Apify-backed LinkedIn profile enrichment, configure an Apify API key.

### Agent Providers

At least one agent provider is required. Configure either:

- a Foundry project endpoint and an Entra service principal with access to that project; or
- an OpenAI-compatible endpoint and its API key.

Evelyn uses the service-principal credential for Foundry project authentication. See [Microsoft's Foundry authentication and authorization guidance](https://learn.microsoft.com/en-us/azure/foundry/concepts/authentication-authorization-foundry) rather than duplicating the provider's general setup instructions here.

## Configuration

Evelyn settings under the `Evelyn` key are documented in the corresponding section of the [Core project README](../Summerdawn.Evelyn/README.md#configuration). The hosted API's user authentication is a separate, top-level `Authentication` section:

| Setting | Type | Description |
|---|---|---|
| `Authentication:Mode` | `None` or `ApiKey` | `None` allows unauthenticated user API access; `ApiKey` requires the configured key. Defaults to `None`. |
| `Authentication:ApiKey` | string | Required when `Mode` is `ApiKey`; clients send it in the `X-Api-Key` header. |

Provider API keys and the server API key are separate credentials: provider keys let Evelyn call model services, while server authentication protects requests to Evelyn.

### Configuration Precedence

The server uses [.NET Configuration providers](https://learn.microsoft.com/en-us/dotnet/core/extensions/configuration) to load settings from multiple sources in a specific order, with later sources overriding earlier ones:

1. **Embedded default settings** - Built-in defaults embedded in the application, unless skipped with `--no-default-settings`
2. **Content-directory settings files** - Settings files provided by the host, when present
3. **Application-data settings file** - `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`, if present and no explicit settings files are supplied
4. **Explicit settings files** - Additional settings files specified with the `--settings` option, in argument order
5. **Environment variables** - System or process environment variables
6. **Verbose logging settings** - Embedded logging settings, when `--verbose` is specified

Setting `Evelyn:DataDirectory` to a nonstandard directory does not change where the standard application settings files are loaded from.

### Default Settings

The server applies these embedded default settings unless default settings are disabled. They establish the normal logging levels and suppress noisy HTTP client and Polly logs:

The Evelyn command-line server includes embedded default settings that provide sensible defaults for most scenarios:

```jsonc
{
  "Evelyn": {
    "Agents": {
      "Types": {
        "Pipeline": {
          "Provider": "Default",
          "Model": "gpt-5.6-luna"
        },
        "Interactive": {
          "Provider": "Default",
          "Model": "gpt-5.6-luna",
          "ReasoningEffort": "Low",
          "ReasoningOutput": "Summary"
        }
      },
      "Providers": {
        // "Default": {
        //   (configured in other config sources)
        // }
      }
    }
  },
  "AllowedHosts": "*",
  "Logging": {
    "LogLevel": {
      // Disable external logs by default.
      "Default": "Warning",
      // Enable normal internal logging.
      "Summerdawn.Evelyn": "Information"
    },
    "File": {
      "LogLevel": {
        // Disable file logging unless overridden.
        "Default": "None"
      }
    }
  }
}
```

If you want to skip, instead of override, these defaults, use the `--no-default-settings` option when starting the server.

## Logging

By default, Evelyn logs its main operational events and API requests, as defined by the .NET logging configuration embedded in the application. The default settings keep application messages at `Information` and suppress external messages below `Warning`.

### Verbose Logging

Use `--verbose` to enable more detailed logging. The verbose settings are equivalent to:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Summerdawn.Evelyn": "Debug",
      "LoggingAgent": "Trace"
    }
  }
}
```

### File Logging

File logging is disabled by default. To enable it, configure the `Logging` section of your application settings file to set the desired log level, for example:

```json
{
  "Logging": {
    "File": {
      "LogLevel": {
        "Default": "Information"
      },
      "OutputDirectory": "C:\\Logs\\Evelyn"
    }
  }
}
```

The output directory is optional; when omitted, logs are written to the `Logs` subdirectory of Evelyn's data directory. The directory is created automatically when file logging is enabled.

Log files are created with timestamped names such as `evelyn-2026-10-03T16-00-00.0000000+02-00-0.log`, and a new file is created once the default maximum size of 10 MB per file is reached. The default filename can be overridden with Karambolo's normal `Logging:File:Files` setting, for example `{ "Files": [ { "Path": "custom-<counter>.log" } ] }`, and the maximum file size can be overridden by setting `Logging:File:MaxFileSize`.

This uses the lightweight, dependency-free Karambolo Microsoft logging provider; it intentionally does not add custom retention or rotation behavior.
