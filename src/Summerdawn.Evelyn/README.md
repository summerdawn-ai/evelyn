# Summerdawn.Evelyn

Core library containing Evelyn's assistant, pipeline, federation, agent infrastructure, clients, shared helpers, configuration, and DI registration. Other runnable projects compose this library rather than duplicating application logic.

## Overview

The core library separates the durable data pipeline from Evelyn's assistant and federation capabilities. The `Pipeline` namespace contains the entry points for the import, conversion, refinement, and cleanup stages described in [docs/PIPELINE.md](../../docs/PIPELINE.md). Agent definitions are embedded resources loaded by a factory, and connector clients are abstracted behind interfaces so their consumers stay transport-agnostic.

### Project Structure

```text
Summerdawn.Evelyn/
├── Agents/                # Agent Framework integration, embedded definitions, instructions, middleware, and tool handlers
├── Assistant/             # Owner-facing conversational service and result model
├── Clients/               # External Microsoft Graph and LinkedIn DMA clients
├── Configuration/         # Configuration sections and extensions
├── DependencyInjection/   # AddEvelynServices and related setup
├── Federation/            # Federation context, grants, peer validation, models, and administration service
├── Health/                # Connector and provider health-check extensions
├── Helpers/               # Shared contact/identity helpers and heuristics
├── Pipeline/              # Pipeline services, results, statistics, and stage namespaces
│   ├── Import/            # Raw-data acquisition workers and models
│   ├── Conversion/        # Deterministic raw -> graph workers and processors
│   └── Refinement/        # Interaction and contact workers, processors, builders, and models
└── Security/              # Security and authentication types
```

### Key Technologies

- **.NET 10** — target framework
- **Microsoft.Agents.AI / Microsoft.Agents.AI.OpenAI** — agent framework and OpenAI-compatible client
- **ModelContextProtocol** — SDK for calling MCP tools
- **Microsoft.Graph** — Microsoft Graph download client
- **Entity Framework Core** (via `Summerdawn.Evelyn.Database`) — graph and application database access

## Key Namespaces

### Agents

The agent layer is infrastructure, not workflow orchestration. See [docs/AGENTS.md](../../docs/AGENTS.md).

- `AIAgentFactory` loads embedded `agents.json` definitions, resolves each agent's configured type through `Evelyn:Agents:Types`, and creates named agents
- `ChatClientFactory` resolves agent types to named providers and models, creating concrete chat clients for chat-completions, Responses, or credential-based Foundry Project providers
- `Instructions` contains agent instructions as embedded markdown resources
- `Middleware` contains middleware to add context-dependent system messages to specific agent instances
- `Tools` contains agent tool definitions, handlers, and model-facing tool descriptions as embedded markdown resources
  - `McpToolRegistry` lazily discovers tools on configured MCP servers

### Clients

Owns external connector clients. Pipeline-facing clients use interfaces so stages stay transport-agnostic; the A2A transport is shared directly by CLI and federation services.

- `MicrosoftGraphPageClient` streams Microsoft Graph pages using continuation-token paging; `MicrosoftGraphAuthenticationHandler` injects the OAuth bearer token for each request
- `MicrosoftGraphAuthenticationSession` owns browser or device-code login and local logout; `InteractiveLoginCredential` supplies silent Graph tokens
- `LinkedInDmaPageClient` streams LinkedIn Member Data Portability API pages using offset-cursor paging; `LinkedInDmaAuthenticationHandler` injects the OAuth bearer token for each request
- `A2AClient` sends questions to configured remote Evelyn A2A endpoints

Client types are grouped in physical folders, but remain in the `Summerdawn.Evelyn.Clients` namespace.

### Pipeline

Owns the durable data-processing entry points, result models, pipeline statistics, and stage namespaces. These types remain in the core assembly until a separate assembly would create a useful runtime or dependency boundary.

- `PipelineOrchestrator` runs imports and conversions for configured connectors, followed by refinement and cleanup in the full pipeline; an interval repeats the complete cycle
- `ImportService` dispatches provider imports
- `ConversionService` dispatches resource-scoped conversions to the corresponding workers
- `RefinementService` coordinates interaction and contact refinement workers without absorbing their per-item responsibilities
- `CleanupService` uses conversion history and pending refinement work to select records for normal cleanup and commits deletions and counts together for each resource
- `StatsService` reports per-table database totals and pending pipeline work for the development harness

#### Import

Owns the direct-import workers that stream connector pages into `raw.db`. See the Import stage in [docs/PIPELINE.md](../../docs/PIPELINE.md#import-stage).

- `MicrosoftImportWorker` streams Microsoft Graph pages into `raw.db` one page at a time, committing each page and its checkpoint together in a single transaction
- `LinkedInImportWorker` streams LinkedIn DMA pages into `raw.db` with the same page-per-transaction checkpoint pattern; accounts for the DMA API's broken paging and error-signaled end-of-data; filters downloaded snapshots by the configured resource-specific filter; and filters by incremental baseline because the DMA API does not provide data in order
- `MicrosoftImportDetails` / `LinkedInImportDetails` are the serializable checkpoint shapes stored in `Run.DetailsJson` for `Import` runs

#### Conversion

Owns the deterministic conversion pipeline from `raw.db` to `graph.db`. See the Conversion stage in [docs/PIPELINE.md](../../docs/PIPELINE.md#conversion-stage).

- `MicrosoftContactConversionWorker` / `MicrosoftContactConversionProcessor` convert one raw Microsoft contact into a source-backed contact aggregate
- `LinkedInConnectionConversionWorker` / `LinkedInConnectionConversionProcessor` create the standalone LinkedIn identity row for one raw connection
- `MicrosoftEmailConversionWorker` / `MicrosoftEmailConversionProcessor` convert one split email conversation window into a graph interaction
- `LinkedInConversationConversionWorker` / `LinkedInConversationConversionProcessor` convert one split LinkedIn conversation window into a graph interaction
- `MicrosoftEventConversionWorker` / `MicrosoftEventConversionProcessor` convert one raw calendar event into a graph interaction with deterministic participations
- `MicrosoftEmailConversationSplitter` / `LinkedInConversationSplitter` group raw messages into inactivity-bounded conversation windows

#### Refinement

Owns refinement on top of the graph. See the Refinement stage in [docs/PIPELINE.md](../../docs/PIPELINE.md#refinement-stage).

- `InteractionEnrichmentWorker` / `InteractionEnrichmentProcessor` enrich one interaction with summaries, attributes, and filtering flags
- `InteractionFilteringProcessor` applies deterministic relevance filtering before enrichment
- `InteractionPromptBuilder` and the `EmailInteractionPromptBuilder`, `LinkedInInteractionPromptBuilder`, and `EventInteractionPromptBuilder` specializations assemble the per-source prompt payloads
- `ContactEnrichmentWorker` / `ContactEnrichmentProcessor` enrich one contact with canonical details, objective summaries, structured attributes, and profile-excerpt notes
- `ContactDeduplicationWorker` / `ContactDeduplicationProcessor` resolve one unresolved identity via attach/promote/delete decisions
- `ContactAttributionWorker` / `ContactAttributionProcessor` attribute eligible LinkedIn contacts to a plausible first-meeting event
- `ContactRollupWorker` / `ContactRollupProcessor` roll one contact up from its visible interactions and participation provenance

#### Cleanup

Tracks raw source material that cleanup must retain for pending refinement. See the Cleanup stage in [docs/PIPELINE.md](../../docs/PIPELINE.md#cleanup-stage).

- `CleanupPendingSources` matches raw records against event IDs, profile keys, and conversation windows

### Assistant

Owns the owner-facing conversational entry point independently of the agent framework infrastructure used to implement it.

- `AssistantService` runs natural-language requests through the assistant agent and resumes a local conversation using the returned `conversationId`
- `ConversationSessionAdapter` restores Microsoft Agent Framework chat history from application storage and appends each completed assistant or federation turn atomically; pipeline agents use only in-memory history

### Federation

Owns peer-to-peer federation between independently hosted Evelyn instances.

- `IFederationContextAccessor` exposes a nullable `FederationContext` containing the federation grant identity authenticated for the current request; the API implements it with `HttpFederationContextAccessor`, and hosts that support federation requests register their own accessor
- `IFederationGrantProvider` / `FederationGrantProvider` load the approved `FederationGrant` (friendly name and policy text) from `app.db`
- `FederationService` manages grants and peers, generates grant API keys, and validates a peer's authenticated `/api/a2a/federation/policy` response before storing its policy

### Helpers

Owns shared contact/identity helpers and heuristics used across import, conversion, and refinement. Extension-method-only types are omitted.

- `ContactManager` / `IContactManager` — canonical contact matching and identity resolution used by conversion and refinement
- `IdentityHelper` / `IdentityHeuristics` — deterministic identity matching heuristics shared across stages
- `InteractionFilter` / `IInteractionFilter` — provider-neutral deterministic relevance filtering for converted interactions
- `InteractionHelper` — shared interaction construction and matching utilities
- `UserIdentityHelper` / `IUserIdentityHelper` — self-identity filtering driven by `Evelyn:User` configuration

## Usage

Host projects reference this library for Evelyn's assistant, federation, pipeline, client, and configuration services. Register the shared services through `AddEvelynServices` from an application composition root.

## Configuration

Evelyn's configuration is read through the public `EvelynSection` class at composition time. Sections live in `Configuration`; agent and credential definitions and runtime options live with their owning features. The JSON layout is structured as follows:

```jsonc
{
  "Evelyn": {
    "DataDirectory": "C:\\Users\\Alice\\AppData\\Local\\Summerdawn.ai\\Evelyn",
    // Agent type routing and provider endpoint configuration
    "Agents": {
      "Types": {
        "Pipeline": {
          "Provider": "MyResponsesProvider",
          "Model": "gpt-5-mini",
          "AllowedTools": [ "web_search", "get_linkedin_profile" ]
        },
        "Assistant": {
          "Provider": "MyResponsesProvider",
          "Model": "gpt-5-mini",
          "ConversationTokenBudget": 64000,
          "ReasoningEffort": "Medium",
          "ReasoningOutput": "Summary"
        },
        "Federation": {
          "Provider": "MyChatProvider",
          "Model": "openai/gpt-5-mini",
          "ConversationTokenBudget": 64000
        }
      },
      "Providers": {
        "MyChatProvider": {
          "Type": "Chat",
          "BaseUrl": "https://openrouter.ai/api/v1",
          "Credential": {
            "Type": "ApiKeyCredential",
            "ApiKey": "example-key"
          }
        },
        "MyResponsesProvider": {
          "Type": "Responses",
          "BaseUrl": "https://myfoundryaccount.openai.azure.com/openai/v1/responses",
          "Credential": {
            "Type": "ApiKeyCredential",
            "ApiKey": "example-key"
          },
          "Tools": [ "web_search" ]
        },
        "MyLocalModel": {
          "Type": "Responses",
          "BaseUrl": "http://localhost:11434/v1",
          "Credential": {
            "Type": "None"
          }
        },
        "MyFoundryProject": {
          "Type": "FoundryProject",
          "BaseUrl": "https://myfoundryaccount.services.ai.azure.com/api/projects/default",
          "Credential": {
            "Type": "ClientSecretCredential",
            "TenantId": "mytenant.com",
            "ClientId": "b2c3d4e5-f6a7-8901-bcde-f12345678901",
            "ClientSecret": "Xy9~Abc123DefGhi456JklMno789Pqr"
          }
        }
      },
      // Optional MCP servers for additional data-gathering tools
      "McpServers": {
        "LinkedInProfileLoader": {
          "Type": "Http",
          "Url": "http://localhost:5157",
          "Tools": [ "get_linkedin_profile" ]
        }
      }
    },
    // Pipeline settings
    "Pipeline": {
      "MaxConcurrentWorkers": 20,
      "FullRollupIntervalDays": 7
    },
    // Known user identity filters
    "User": {
      "EmailAddresses": [ "alice@contoso.com" ],
      "Names": [ "Alice Example" ],
      "ProfileUrls": [ "https://linkedin.com/in/alice-example" ]
    },
    // Connector credentials and endpoints
    "Connectors": {
      "Microsoft": {
        "UserId": "alice@contoso.com",
        "Credential": {
          "Type": "ClientSecretCredential",
          "TenantId": "contoso.com",
          "ClientId": "b2c3d4e5-f6a7-8901-bcde-f12345678901",
          "ClientSecret": "123~456"
        }
      },
      "LinkedIn": {
        "UserId": "alice@contoso.com",
        "Credential": {
          "Type": "AccessTokenCredential",
          "AccessToken": "ABC123"
        }
      }
    },
    // The designated remote Evelyn used by `evelyn ask --remote`
    "Remote": {
      "Endpoint": "https://evelyn.example/api/a2a",
      "Credential": {
        "Type": "ApiKeyCredential",
        "ApiKey": "remote-api-key"
      }
    }
  }
}
```

All settings below live under the `Evelyn` key. `EvelynSection` describes the locally composed services; hosts bind `Evelyn:Remote` separately to `A2AClientOptions`.

### Configuration Reference

#### Root

|Name|Type|Description|Example|
|----|----|-----------|-------|
|DataDirectory|`string`|Directory for Evelyn databases and runtime data|`"C:\Users\Alice\AppData\Local\Summerdawn.ai\Evelyn"`|

When `DataDirectory` is unset, Evelyn defaults to `%LOCALAPPDATA%\Summerdawn.ai\Evelyn` at runtime (`%LOCALAPPDATA%` meaning `%USERPROFILE%\AppData\Local` on Windows and `$HOME/.local/share` on Linux). Do not use literal `%LOCALAPPDATA%` — configuration does not expand environment variables. Leave the key unset to use the built-in default or set an absolute path.

#### Agents: Types

The `Agents:Types` dictionary maps each agent type to a named provider and model. Configure `Pipeline` for refinement, `Assistant` for the owner's assistant and `Federation` for incoming peer questions. Each type has independent settings.

|Name|Type|Description|Example|
|----|----|-----------|-------|
|Provider|`string` (required)|Provider key from `Agents:Providers` to use for this agent type|`"MyResponsesProvider"`|
|Model|`string` (required)|Model or deployment name to use on the configured provider|`"gpt-5-mini"`|
|ConversationTokenBudget|`int` (optional)|Message token budget for `Assistant` and `Federation` before automatic context compaction|`64000`|
|ReasoningEffort|`ReasoningEffort` (optional)|Reasoning effort hint passed to the model|`"Medium"`|
|ReasoningOutput|`ReasoningOutput` (optional)|Controls whether provider reasoning content is returned and at what level|`"Summary"`|
|AllowedTools|`string[]` (optional)|Names of provider or MCP tools that agents of this type may use; defaults to no tools|`["web_search", "get_linkedin_profile"]`|

Set `ConversationTokenBudget` below the model's context limit, leaving room for instructions, tool definitions, output, and estimation error. Without a budget, agents replay the full conversation on each turn.

`AllowedTools` only defines which tools agents of this type _may_ use, and if neither the agent's provider nor an MCP server registers a tool with that name, it will not be available to the agent. See [Agents: Providers](#agents-providers) and [Agents: MCP Servers](#agents-mcp-servers) for how to register provider and MCP tools, respectively.

Only enrichment agents can use configured `Pipeline` tools. The owner's assistant uses `Assistant` tools. `Federation` ignores `AllowedTools` and uses only its built-in database query tool.

#### Agents: Providers

The `Agents:Providers` dictionary defines named provider endpoints. Each entry key is the provider name referenced in `Agents:Types`:

|Name|Type|Description|Example|
|----|----|-----------|-------|
|Type|`AgentProviderType` (required)|Endpoint protocol — `Chat` for OpenAI-compatible chat completions, `Responses` for OpenAI Responses, or `FoundryProject` for a Foundry project endpoint|`"Responses"`|
|BaseUrl|`string` (required)|Provider root URL or full `/chat/completions` or `/responses` endpoint URL; for `FoundryProject`, the project URL ending in `/api/projects/<project>`|`"https://myfoundryaccount.openai.azure.com/openai/v1/responses"`|
|Credential|object|`Type` defaults to `ApiKeyCredential` for `Chat` and `Responses`, or `DefaultAzureCredential` for `FoundryProject`.|`{ "ApiKey": "example-key" }`|
|Tools|`string[]` (optional)|Provider-hosted tools available to agent types that allow them; empty by default. |`["web_search"]`|

Configure `Credential` as follows:

- For `Chat` and `Responses`, set `ApiKey` to the key, or set `Type` to `None` for an unauthenticated endpoint.
- For [Sign In with ChatGPT](../Summerdawn.Evelyn.Server/README.md#sign-in-with-chatgpt), use `Responses` with `Type` set to `ChatGptLoginCredential` and `BaseUrl` set to `https://api.openai.com/v1/responses`.
- For `FoundryProject`, use [`DefaultAzureCredential`](https://learn.microsoft.com/en-us/dotnet/azure/sdk/authentication/credential-chains#defaultazurecredential-overview) or explicitly set `Type` to `ManagedIdentityCredential`, `AzureCliCredential`, or `ClientSecretCredential`.

Only `Responses` and `FoundryProject` support provider-hosted tools.

Each agent provider has an independent HTTP resilience pipeline, which uses exponential backoff and jitter to recover from transient failures, and ignores retry-after headers so short hints cannot override backoff. However, resilience policies alone cannot guarantee staying within a request or token-rate budget, so if excessive throttling `429` responses occur, adjust `MaxConcurrentWorkers` as described in [Pipeline](#pipeline-1) to safely stay within the available quota.

#### Agents: MCP Servers

The optional `Agents:McpServers` dictionary defines independently operated MCP servers providing additional data-gathering tools. Each entry key is the server's friendly name:

|Name|Type|Description|Example|
|----|----|-----------|-------|
|Type|`McpServerType`|Transport type: `Http` or `Stdio`; defaults to `Http`|`"Http"`|
|Url|`string` (required for `Http`)|MCP endpoint URL, including any endpoint path; both HTTP and HTTPS are supported|`"http://localhost:5157"`|
|Command|`string` (required for `Stdio`)|Executable used to launch the stdio MCP server|`"dnx"`|
|Args|`string[]` (optional for `Stdio`)|Argument tokens passed to the executable|`["Summerdawn.Mcpifier.Server", "--yes", "--", "--mode", "stdio"]`|
|Env|`object` (optional for `Stdio`)|Explicit child-process environment values, merged with the SDK's standard runtime-variable allowlist|`{ "LOOKUP_API_KEY": "..." }`|
|Tools|`string[]` (required)|Nonempty list of exact server-defined tool names that are made available to agent types that allow them|`["get_linkedin_profile"]`|

Only explicitly listed tools are made available, even if the server advertises other tools. Which tools an agent may use in the end is controlled per agent type. See [Agents: Types](#agents-types) for how to configure the allowed list of tools for an agent type.

#### Pipeline

The `Pipeline` section controls custom pipeline settings:

|Name|Type|Description|Example|
|----|----|-----------|-------|
|MaxConcurrentWorkers|`int` (optional)|Maximum number of simultaneous workers per refinement pass|`50`|
|FullRollupIntervalDays|`int` (optional)|Full contact rollup interval in days (`0` for every review)|`7`|

Setting a custom value for `MaxConcurrentWorkers` also applies to the maximum number of concurrent refinement pipeline agent requests, and can help reduce model-provider `429` responses.

#### User

The settings in the `User` section define the known self-identity filters applied across import, conversion, and refinement. Each setting accepts exact strings or simple wildcard patterns:

|Name|Type|Description|Example|
|----|----|-----------|-------|
|EmailAddresses|`string[]` (optional)|Self-email filters used to suppress user-owned participants|`["alice@contoso.com"]`|
|Names|`string[]` (optional)|Self-name filters used to suppress user-owned mention candidates|`["Alice Example"]`|
|ProfileUrls|`string[]` (optional)|Self-LinkedIn-profile filters used to suppress user-owned participants|`["https://linkedin.com/in/alice-example"]`|

#### Connectors: Microsoft

The settings in the `Connectors:Microsoft` section provide credentials for Microsoft Graph access:

|Name|Type|Description|Example|
|----|----|-----------|-------|
|UserId|`string` (required)|Microsoft account user identifier|`"alice@contoso.com"`|
|Credential|object (optional)|Defaults to `InteractiveLoginCredential` with the embedded server settings|`{ "TenantId": "contoso.com" }`|

If signing in to a specific tenant or personal Microsoft account fails, set `TenantId` to the tenant id or `consumers` for personal accounts.

#### Connectors: LinkedIn

The settings in the `Connectors:LinkedIn` section provide credentials for LinkedIn DMA API access:

|Name|Type|Description|Example|
|----|----|-----------|-------|
|UserId|`string` (required)|LinkedIn user identifier|`"alice@contoso.com"`|
|Credential:Type|`string` (optional)|Defaults to `InteractiveLoginCredential`.|`"AccessTokenCredential"`|
|Credential:AccessToken|`string` (required for `AccessTokenCredential`)|Personal application access token|`"AQVxAbcDefGhiJklMnoPqrStuVwxYz12"`|

#### Remote

The `Remote` section defines the designated remote Evelyn used when a client such as the Server CLI explicitly selects remote execution. Merely configuring this section does not redirect local operations.

|Name|Type|Description|Example|
|----|----|-----------|-------|
|Endpoint|`string` (required for remote use)|Exact HTTP or HTTPS A2A endpoint, without `/message:send`|`"https://evelyn.example/api/a2a"`|
|Credential:Type|`string`|`ApiKeyCredential` (default) or `None` for an anonymous endpoint|`"ApiKeyCredential"`|
|Credential:ApiKey|`string` (required for `ApiKeyCredential`)|API key sent in the `X-Api-Key` request header|`"remote-api-key"`|
