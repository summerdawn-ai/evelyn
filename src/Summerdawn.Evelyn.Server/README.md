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
│   ├── Pipeline/       # import, refinement, and cleanup commands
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

   `init` creates initial databases and an `appsettings.json` without overwriting existing files. When you provide `--directory`, pass that directory's `appsettings.json` to subsequent commands with `--settings`.

   > Note: Evelyn uses SQLite [write-ahead logging](https://www.sqlite.org/wal.html) for data storage, which does not support network shares, so do not place the data directory on a NAS or network-mounted filesystem.

3. Configure the default agent provider and source connectors, then sign in to the connectors. This example uses an OpenAI API key as described in [API Keys](#api-keys):

   ```bash
   evelyn config provider add Default --type Responses --base-url https://api.openai.com/v1

   export EVELYN__AGENTS__PROVIDERS__DEFAULT__CREDENTIAL__APIKEY="<openai-api-key>"

   evelyn config connector add microsoft --user-id me@example.com
   evelyn config connector add linkedin --user-id me@example.com

   evelyn login connector Microsoft
   evelyn login connector LinkedIn
   ```

   Run the remaining commands in the same shell so Evelyn can read the API key. See [Config](#config) and [Login and Logout](#login-and-logout) for details, and [Authorization](#authorization) for provider requirements and custom credentials.
4. Optionally configure external data-retrieval tools (and start the MCP server), for example:

   ```bash
   evelyn config mcp add LinkedInProfileLoader --type Http --url http://localhost:5157 --tools get_linkedin_profile
   evelyn config agent add Pipeline --provider Default --model gpt-5.6-luna --allowed-tools get_linkedin_profile
   ```
  
   See [Configuring MCP Tools](#configuring-mcp-tools) for details.
5. Set an API key for Evelyn's hosted user-facing endpoints:

   ```bash
   evelyn config auth update --mode ApiKey --api-key "<server-api-key>"
   ```
6. Verify your configuration:

   ```bash
   evelyn health
   ```
7. Start Evelyn:

   ```bash
   evelyn run
   ```
8. Optionally install and run [cloudflared](https://github.com/cloudflare/cloudflared) in a second terminal to tunnel the local endpoint to an internet-accessible URL:

   ```bash
   cloudflared tunnel --url http://localhost:5002
   ```

   If the server reports a different listening port, use that port in the tunnel URL.

9. Open the Dashboard at the URL printed by Evelyn, or at the URL printed by `cloudflared` when tunneling. If API-key authentication is enabled, the Dashboard prompts for the configured API key.

See [Usage](#usage) for all command groups and [Configuration](#configuration) for the complete settings reference.

## Installation

### As a Standalone Binary

Download the platform-specific, self-contained binary for your operating system and architecture from [Evelyn's GitHub Releases](https://github.com/summerdawn-ai/evelyn/releases). Supported platforms are Windows (x64 and ARM64) and Linux (x64 and ARM64). These standalone binaries do not require a separate .NET runtime installation.

### In a Docker Compose Project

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

Use `config` to manage the settings file. Its subcommands are `connector`, `user`, `provider`, `agent`, `mcp`, `pipeline`, `auth`, and `remote`.

Commands read or modify one settings file: the default local application-data file, or the file selected with `--settings <path>`.

On update, omitted options keep their current values, and supplied arrays replace all current values. Use `--clear-<option>` to remove a set optional value and restore any inherited default.

> Note: All configuration writes (`add`, `update`, and `remove`) remove JSON comments, including commented-out sections. Updates also remove extra properties from the updated entry and its subsections because the entry is replaced using its supported options type.

#### Connector

Use `config connector` to manage Microsoft and LinkedIn connectors:

```bash
evelyn config connector add microsoft --user-id mailbox@example.com
evelyn config connector list
evelyn config connector show microsoft
evelyn config connector update microsoft --resources Contacts Email Calendar --interaction-max-age P90D
evelyn config connector remove microsoft
```

Options `--resources` and `--interaction-max-age` are optional and default to all resources and all interactions, respectively. Connector `show` and `list` redact access tokens and credential values.

##### Microsoft Credentials

Normally, you do not need to specify `--credential` for a Microsoft connector if you are using interactive login. However, if you have trouble signing in to a specific Entra tenant or a personal Microsoft account, use `--credential` to set `TenantId`:

```bash
# Specific Entra ID tenant
evelyn config connector update microsoft --credential "TenantId=<tenant-id-or-domain>"

# Microsoft personal account
evelyn config connector update microsoft --credential TenantId=consumers
```

To use a client secret, register your application as described in [Custom Credentials](#custom-credentials). Then configure the connector and supply the client secret as an environment variable:

```bash
evelyn config connector update microsoft --credential Type=ClientSecretCredential "TenantId=<tenant>" "ClientId=<client>"

# Set the client secret for the current shell session
export EVELYN__CONNECTORS__MICROSOFT__CREDENTIAL__CLIENTSECRET="<my-client-secret>"
```

##### LinkedIn Credentials

You do not need to specify `--credential` for a LinkedIn connector unless you want to use a personal access token. In that case, generate a token as described in [Custom Developer Token](#custom-developer-token). Then configure the connector and supply the token as an environment variable:

```bash
evelyn config connector update linkedin --credential Type=AccessTokenCredential

# Set the access token for the current shell session
export EVELYN__CONNECTORS__LINKEDIN__CREDENTIAL__ACCESSTOKEN="<my-personal-token>"
```

#### User

Use `config user` to manage the local user's identity settings:

```bash
evelyn config user show
evelyn config user update --email-addresses me@example.com %@example.com --names "Example User"
```

#### Provider

Use `config provider` to manage named agent providers:

```bash
evelyn config provider add Default --type Chat --base-url https://openrouter.ai/api/v1
evelyn config provider add OpenAI --type Responses --base-url https://api.openai.com/v1 --tools web_search
evelyn config provider list
evelyn config provider show Default
evelyn config provider update Default --credential "ApiKey=<secret>"
evelyn config provider remove Default
```

Providers of type `Responses` and `FoundryProject` can use `--tools` to register provider-hosted tools. Currently, the only supported tool is `web_search`, which is disabled by default due to privacy implications.

When changing provider type, clear or replace incompatible settings in the same command. For example, switching a provider with hosted tools to `Chat` requires `--clear-tools`.

##### Provider Credentials

`Chat` and `Responses` providers use `ApiKeyCredential` by default. Obtain a key with the permissions described in [API Keys](#api-keys). Then supply it as an environment variable, for example:

```bash
export EVELYN__AGENTS__PROVIDERS__DEFAULT__CREDENTIAL__APIKEY="<provider-api-key>"
```

For an unauthenticated endpoint such as [local Ollama](https://docs.ollama.com/api/openai-compatibility), select `None` explicitly:

```bash
evelyn config provider add Local --type Responses --base-url http://localhost:11434/v1 --credential Type=None
```

To use your ChatGPT plan as described in [Sign In with ChatGPT](#sign-in-with-chatgpt), configure a `Responses` provider with `ChatGptLoginCredential` and set `--base-url` to exactly `https://api.openai.com/v1/responses`:

```bash
evelyn config provider add ChatGPT --type Responses --base-url https://api.openai.com/v1/responses --credential Type=ChatGptLoginCredential
```

`FoundryProject` uses `DefaultAzureCredential` by default. See [Agents: Providers](https://github.com/summerdawn-ai/evelyn/blob/main/src/Summerdawn.Evelyn/README.md#agents-providers) in the core library README for other supported credential types.

For both providers and connectors, `--credential` replaces the entire credential section with the supplied `KEY=VALUE` entries. Omit it to preserve existing settings or use `--clear-credential` to remove the override. The `show` and `list` commands redact credentials.

#### Agent

Use `config agent` to configure `Pipeline` for refinement, `Assistant` for your assistant and `Federation` for incoming peer questions.

```bash
evelyn config agent add Pipeline --provider Default --model gpt-5.6-luna
evelyn config agent add Assistant --provider Default --model gpt-6.1-terra --reasoning-effort High --reasoning-output Summary
evelyn config agent add Federation --provider Default --model gpt-6.1-terra --reasoning-effort Low
evelyn config agent list
evelyn config agent show Pipeline
evelyn config agent update Pipeline --model gpt-6-luna
evelyn config agent remove Pipeline
```

All three roles have embedded defaults. Use `add` with `--provider` and `--model` when a role is not already defined in your settings file, or `update` to change an existing persisted role. Removing persisted settings restores the embedded defaults unless `--no-default-settings` is used; `add` also lets a no-default-settings deployment define its own roles.

`Federation` starts with the same defaults as `Assistant`. Changes to either role apply only to that role. If you use a named provider other than `Default` for both, configure it on both roles. Federation ignores custom tools and uses only its built-in database query tool.

#### MCP

Use `config mcp` to manage MCP servers and their tools:

```bash
# Add an HTTP MCP server
evelyn config mcp add LinkedInProfileLoader --type Http --url http://localhost:5157 --tools get_linkedin_profile

# Add a stdio MCP server
evelyn config mcp add LocalLookup --type Stdio --command node --args ./lookup-server.js --env LOOKUP_API_KEY=replace-me --tools lookup_contact

# Inspect, update, or remove MCP servers
evelyn config mcp list
evelyn config mcp show LinkedInProfileLoader
evelyn config mcp update LinkedInProfileLoader --tools get_linkedin_profile
evelyn config mcp remove LinkedInProfileLoader
```

For HTTP servers, `--url` must include any MCP route, such as `/mcp`, required by your server. For stdio servers, `--command` is required; optionally provide one or more `--args` and `--env KEY=VALUE` entries. Arguments beginning with `-` must be quoted, e.g. `--args "--verbose"`, and `--` must be specified separately as `--args=--` to be interpreted correctly.

Registered MCP tools must still be allowed per agent type in order to be made available. See [Configuring MCP Tools](#configuring-mcp-tools) for more information on setting up and managing MCP tools with Evelyn.

#### Pipeline

Use `config pipeline` to manage custom pipeline settings:

```bash
evelyn config pipeline show
evelyn config pipeline update --max-concurrent-workers 40
evelyn config pipeline update --clear-max-concurrent-workers
```

#### Auth

Use `config auth` to manage authentication for Evelyn's hosted API and dashboard:

```bash
evelyn config auth show
evelyn config auth update --mode ApiKey --api-key "<server-api-key>"
```

This controls access to Evelyn, not authentication to Microsoft or other external providers. Use `--mode None` to disable user-facing API authentication and remove the persisted key.

#### Remote

Use `config remote` to set the endpoint for `ask --remote` as described in [Ask](#ask). The API key can come from `EVELYN__REMOTE__CREDENTIAL__APIKEY`.

```bash
evelyn config remote update --endpoint https://evelyn.example/api/a2a --credential Type=ApiKeyCredential
evelyn config remote show
evelyn config remote update --clear-endpoint --clear-credential
```

### Login and Logout

Use `login` and `logout` to manage interactive sign-ins for connectors and agent providers. Use Ctrl+C to cancel a login attempt, stop running Evelyn processes before using `logout`, and rerun `login` with the same settings if Evelyn asks you to sign in again.

#### Connector

Use `login connector` and `logout connector` to manage sign-ins for connectors:

```bash
evelyn login connector Microsoft
# For headless or remote installations
evelyn login connector Microsoft --device-code
# For environments without OS-protected secret storage
evelyn login connector Microsoft --unencrypted
evelyn health connector Microsoft
evelyn logout connector Microsoft

evelyn login connector LinkedIn
evelyn health connector LinkedIn
evelyn logout connector LinkedIn
```

Login and logout require a configured connector with `InteractiveLoginCredential`, the default for both Microsoft and LinkedIn.

For Microsoft only, use `--device-code` to open the printed URL on another device and enter the code. After signing in, use `health connector Microsoft` to check access to the configured mailbox.

Evelyn reuses the saved sign-in for health checks and imports without prompting. Logout removes the saved local sign-in, but does not delete imported data or configuration, sign you out of your browser, or revoke permissions granted to the application.

#### Provider

Use `login provider` and `logout provider` to manage sign-ins for providers:

```bash
evelyn login provider ChatGPT
evelyn logout provider ChatGPT
```

Provider login and logout require a `Responses` provider configured with `ChatGptLoginCredential` as described in [Provider Credentials](#provider-credentials). Use the configured provider name.

When logging out, Evelyn tries to revoke the ChatGPT session, and clears local tokens even if revocation fails. By default, it keeps the registration for the same account. To switch accounts, use `--clear` to remove the local registration and create a new registration on the next sign-in.

#### Token Storage

Evelyn saves login tokens in its application database, using OS-protected storage by default (DPAPI on Windows, keyring on Linux, Keychain on macOS). OS-protected tokens are not portable. Run `login` and subsequent commands as the same user, and sign in again when moving to another machine.

If protected storage is unavailable (e.g. if Evelyn is running in a Docker container), use `--unencrypted` at login to store tokens in the application database unencrypted. Protect the data directory and its backups when using this option.

### Health

Use `health` to verify configured providers, connectors, agents, and MCP servers without importing or changing data:

```bash
# Check everything
evelyn health

# Check a specific configuration
evelyn health provider Default
evelyn health connector microsoft
evelyn health agent pipeline
evelyn health mcp LinkedInProfileLoader
```

Health checks verify each target without importing or changing data. MCP checks verify server reachability and selected-tool availability without calling tools.

Missing optional connectors are reported as warnings during aggregate health checks. Aggregate health returns a failure exit code if any configured check fails or if neither source connector is configured. A named health check fails when its target is absent, incomplete, or cannot authenticate.

### Pipeline

Use `import` to import pending data from configured connectors:

```bash
evelyn import
evelyn import --once
evelyn import --connector Microsoft --interval PT12H
```

By default, `import` repeats every 15 minutes. Supply `--interval` to change the cadence or `--once` to run a single pass. Previous interrupted or faulted runs are recovered automatically. Use `import --full` for one pass that ignores previous progress.

Use `refine` to run refinement for unrefined imported data:

```bash
evelyn refine
evelyn refine --once
evelyn refine --interval PT12H
```

By default, `refine` repeats every 15 minutes. Supply `--interval` to change the cadence, or `--once` to run only one pass.

Use `cleanup` to remove raw source data that Evelyn no longer needs for refinement:

```bash
evelyn cleanup
evelyn cleanup --once
evelyn cleanup --connector Microsoft --interval PT12H
evelyn cleanup --connector LinkedIn --once
```

Standalone cleanup runs immediately and repeats every 24 hours by default. It needs no provider credentials and considers all stored resources, including those from disabled or removed connectors. Use `--connector` to limit the scope.

> **Warning:** `--force` discards all raw payloads in scope, including unconverted and pending work, then exits. Because import checkpoints remain intact, recovery may require `evelyn import --full`.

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

Like `serve`, `run` starts at port `5002` and selects the next available port when no `--port` is supplied. Each pipeline cycle runs import, conversion, refinement, and then normal cleanup. The cycle repeats every 15 minutes by default; supply `--interval` to change the cadence. Automatic cleanup never uses `--force`.

### Ask

Use `ask` to ask the local assistant, or use the ID in the logged response to continue the conversation, even after a restart:

```bash
evelyn ask "Who did I meet last week?"
evelyn ask "What else happened then?" --conversation-id "<conversation-id>"
```

To ask a designated remote Evelyn instance, set the remote A2A endpoint and credential in the same session and use `--remote`:

```bash
export EVELYN__REMOTE__ENDPOINT="https://evelyn.example/api/a2a"
export EVELYN__REMOTE__CREDENTIAL__TYPE=ApiKeyCredential
export EVELYN__REMOTE__CREDENTIAL__APIKEY="<remote-api-key>"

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

## Configuring MCP Tools

External MCP tools extend Evelyn's information gathering during refinement and assistant conversations. For example, a public-profile tool can supply current professional information for a contact. No MCP tools are configured by default.

### Connect an Existing MCP Server

1. Choose the exact tool names advertised by the server and where they should be available: `Pipeline` for enrichment, `Assistant` for the assistant, or both.
2. Register the server using the `evelyn config mcp add` command with the selected tools, for example:

   ```bash
   evelyn config mcp add ExistingLinkedInProfileLoader --type Http --url https://mcp.example.com/mcp --tools get_linkedin_profile
   ```

3. Add the tool to each agent type's allow-list, for example:

   ```bash
   evelyn config agent update Pipeline --allowed-tools get_linkedin_profile
   evelyn config agent update Assistant --allowed-tools get_linkedin_profile
   ```

4. If the server is using HTTP mode, ensure that it is running.
5. Check the connection using the `evelyn health mcp` command, for example:

   ```bash
   evelyn health mcp ExistingLinkedInProfileLoader
   ```
6. Try an assistant request or refinement that should use the tool and check its behavior. Evelyn passes the server's tool descriptions and schemas unchanged to the agent, so verify that they provide enough guidance for the intended use.

For HTTP, Evelyn connects to an existing endpoint and does not start the server. For stdio, Evelyn launches and owns the configured child process for the MCP connection lifetime. See [Usage](#usage) for details on any commands.

### Create a Custom MCP Gateway with Mcpifier

If the information you want to retrieve is available through an HTTP API, you can use the open-source [Mcpifier](https://github.com/summerdawn-ai/mcpifier) gateway to expose that API as MCP tools.

1. See the [Mcpifier server README](https://github.com/summerdawn-ai/mcpifier/blob/main/src/Summerdawn.Mcpifier.Server/README.md) to create tool mappings and configure access to the upstream API.
2. Give each tool a useful description: explain what information it retrieves, when a lookup is worthwhile, and when existing information should be reused. For example:

   > Get the public LinkedIn profile for a contact from their full profile URL. This tool can incur external API charges. Use it during refinement if, and only if, there is no existing public-profile information for that contact that is newer than 30 days, or when the user explicitly asks for the latest LinkedIn profile information for a specific contact. The response is JSON. Do not store or reproduce the raw JSON; summarize relevant profile details in prose.

   Adapt the description to your own lookup policy and costs. For example, you might allow only explicit user requests, restrict automatic lookups to strong relationships, or set a freshness threshold.
3. Choose HTTP for an independently hosted gateway, or configure stdio to let Evelyn launch Mcpifier. With the .NET 10 SDK, the stdio arguments can run Mcpifier directly from its NuGet package, for example:

   ```bash
   evelyn config mcp add LinkedInProfileLoader --type Stdio --command dnx --args=Summerdawn.Mcpifier.Server --args=--yes --args=-- --args=--mode --args=stdio --args=--settings --args=path/to/appsettings.json --args=--mappings --args=path/to/mappings.json --tools get_linkedin_profile
   ```

   Stdio starts the gateway as Evelyn's child process; do not start a second copy separately.
   
   To run Mcpifier separately over HTTP instead, start the gateway and register its URL, for example:

   ```bash
   # Do this in a separate process
   dnx Summerdawn.Mcpifier.Server --yes -- serve --mode http --settings path/to/appsettings.json --mappings path/to/mappings.json

   evelyn config mcp add LinkedInProfileLoader --type Http --url http://localhost:5157 --tools get_linkedin_profile
   ```

   See Mcpifier's [server documentation](https://github.com/summerdawn-ai/mcpifier/blob/main/src/Summerdawn.Mcpifier.Server/README.md) for package execution and configuration details.
4. Add the tool to each agent type's allow-list, for example:

   ```bash
   evelyn config agent update Pipeline --allowed-tools get_linkedin_profile
   evelyn config agent update Assistant --allowed-tools get_linkedin_profile
   ```
5. Check the connection using the `evelyn health mcp` command, for example:

   ```bash
   evelyn health mcp LinkedInProfileLoader
   ```
6. Try an assistant request or refinement that should use the tool and check its behavior. If necessary, update the tool descriptions in the Mcpifier configuration and restart the gateway and Evelyn.

See [Usage](#usage) for details on any commands.

### Examples

See the [MCP examples folder](https://github.com/summerdawn-ai/evelyn/blob/main/tools/Mcp/README.md) for examples of MCP servers that can be used with Evelyn.

## Authorization

Evelyn uses connection-specific application credentials to connect to external providers and connectors.

### Microsoft

By default, Evelyn uses its own Microsoft application registration and interactive delegated login. No custom app or client secret is needed. See [Microsoft Credentials](#microsoft-credentials) for tenant and personal-account settings.

For browser login, the Microsoft Authentication Library (MSAL) selects an available port and receives the callback at `http://localhost:<port>/`.

#### Custom Credentials

If you want to use a custom, single-tenant application or enable non-interactive, app-only access, register an app in [Microsoft Entra](https://learn.microsoft.com/en-us/entra/identity-platform/quickstart-register-app) with the following settings:

| Setting | Delegated Login | Application Access |
|---|---|---|
| Graph permissions | `Contacts.Read`, `Mail.Read`, `Calendars.Read`; additionally `User.Read` for delegated login | Same mailbox permissions as Delegated Login |
| Redirect URI | `http://localhost` under Mobile and desktop applications | Not required |
| Public client flows | Enabled | Not required |
| Certificates & secrets | Not required | Create client secret |

See the [Microsoft Graph permissions reference](https://learn.microsoft.com/en-us/graph/permissions-reference) for details and [Microsoft Credentials](#microsoft-credentials) to configure your application.

### LinkedIn

By default, Evelyn uses its own LinkedIn application and interactive login.

When you sign in as described in [Connector](#connector-1), Evelyn receives the browser callback at `http://localhost:8784/auth/callback` and then exchanges the authorization code through the [LinkedIn OAuth bridge](https://github.com/summerdawn-ai/linkedin-oauth-bridge).

#### Custom Developer Token

To use your own LinkedIn application, follow [LinkedIn's Member Data Portability guide](https://learn.microsoft.com/en-us/linkedin/dma/member-data-portability/member-data-portability-member) to request access and generate a token. See [LinkedIn Credentials](#linkedin-credentials) to configure the connector.

### Agent Providers

#### API Keys

`Chat` and `Responses` providers use an API key by default. The key needs access to the selected model and permission to call the Chat Completions or Responses endpoint, respectively. See [OpenAI's API key permissions](https://help.openai.com/en/articles/8867743-assign-api-key-permissions) and [Provider Credentials](#provider-credentials).

#### Foundry Projects

Grant the Azure identity access to the Foundry project and its model deployments as described in [Microsoft's authentication and authorization guidance](https://learn.microsoft.com/en-us/azure/foundry/concepts/authentication-authorization-foundry).

#### Sign In with ChatGPT

To use your own ChatGPT plan, configure a `Responses` provider as described in [Provider Credentials](#provider-credentials). Then sign in as described in [Provider](#provider-1). Evelyn receives the browser callback at `http://127.0.0.1:1455/auth/callback`.

> Note: Your ChatGPT plan cannot serve other users' requests, so `Federation` cannot use it. Assigning this provider to `Pipeline`, including through `Default`, means that you authorize background refinement on your ChatGPT plan. If you do not want to use your ChatGPT plan for background refinement, configure a separate provider for `Pipeline` as described in [Agent](#agent). See [OpenAI's terms](https://openai.com/policies/sign-in-with-chatgpt-terms/) for details.

## Configuration

Evelyn settings under the `Evelyn` key are documented in the corresponding section of the [core library README](https://github.com/summerdawn-ai/evelyn/blob/main/src/Summerdawn.Evelyn/README.md#configuration). The hosted API's user authentication is a separate, top-level `Authentication` section:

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

```jsonc
{
  "Evelyn": {
    "Connectors": {
      "Microsoft": {
        "Credential": {
          "Type": "InteractiveLoginCredential",
          "ClientId": "cfd41d5c-3902-4a98-8d74-f6a548a16270"
        }
      }
    },
    "Agents": {
      "Types": {
        "Pipeline": {
          "Provider": "Default",
          "Model": "gpt-5.6-luna"
        },
        "Assistant": {
          "Provider": "Default",
          "Model": "gpt-5.6-luna",
          "ConversationTokenBudget": 64000,
          "ReasoningEffort": "Low",
          "ReasoningOutput": "Summary"
        },
        "Federation": {
          "Provider": "Default",
          "Model": "gpt-5.6-luna",
          "ConversationTokenBudget": 64000,
          "ReasoningEffort": "Low",
          "ReasoningOutput": "Summary"
        }
      },
      "Providers": {
        // "Default": {
        //   (configured in other config sources)
        // }
      }
    },
    "Pipeline": {
      "MaxConcurrentWorkers": 20,
      "FullRollupIntervalDays": 7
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
