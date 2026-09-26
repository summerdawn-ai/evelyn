# Summerdawn.Evelyn

Core library containing Evelyn's assistant, pipeline, federation, agent infrastructure, clients, shared helpers, configuration, and DI registration. Other runnable projects compose this library rather than duplicating application logic.

## Overview

The core library separates the durable data pipeline from Evelyn's assistant and federation capabilities. The `Pipeline` namespace contains the pipeline entry points and the import, conversion, and refinement stage namespaces described in [docs/PIPELINE.md](../../docs/PIPELINE.md). Agent definitions are embedded resources loaded by a factory, and all external clients (Microsoft, LinkedIn, Apify) are abstracted behind interfaces so their consumers stay transport-agnostic.

### Project Structure

```text
Summerdawn.Evelyn/
├── Agents/                # Agent Framework integration, embedded definitions, instructions, middleware, and tool handlers
├── Assistant/             # Owner-facing conversational service and result model
├── Clients/               # Shared client contracts plus physical Microsoft, LinkedIn, and Apify folders
├── Configuration/         # EvelynOptions and related option types
├── DependencyInjection/   # AddEvelynServices and related setup
├── Federation/            # Federation context, grants, peer validation, models, and administration service
├── Health/                # Connector and provider health-check extensions
├── Helpers/               # Shared contact/identity helpers and heuristics
├── Pipeline/              # Pipeline services, results, statistics, and stage namespaces
│   ├── Import/            # Raw-data acquisition workers and models
│   ├── Conversion/        # Deterministic raw -> derived workers and processors
│   └── Refinement/        # Interaction and contact workers, processors, builders, and models
└── Security/              # Request-scoped federation authentication contracts
```

### Key Technologies

- **.NET 10** — target framework
- **Microsoft.Agents.AI / Microsoft.Agents.AI.OpenAI** — agent framework and OpenAI-compatible client
- **Microsoft.Graph** — Microsoft Graph download client
- **Entity Framework Core** (via `Summerdawn.Evelyn.Database`) — derived and shared database access

## Key Namespaces

### Agents

The agent layer is infrastructure, not workflow orchestration. See [docs/AGENTS.md](../../docs/AGENTS.md).

- `AIAgentFactory` loads embedded `agents.json` definitions, resolves each agent's configured type through `Evelyn:Agents:Types`, and creates named agents
- `ChatClientFactory` resolves agent types to named providers and models, creating concrete chat clients for chat-completions, Responses, or credential-based Foundry Project providers
- `ThrottledChatClient` wraps provider chat clients and uses the provider's optional `MaxConcurrentSessions` setting to gate normal and streaming agent calls
- `Instructions` contains agent instructions as embedded markdown resources
- `Tools` contains agent tool definitions, handlers, and model-facing tool descriptions as embedded markdown resources
- `Middleware` contains middleware to add context-dependent system messages to specific agent instances

### Clients

Owns external and cache-backed clients. Pipeline-facing clients use interfaces so stages stay transport-agnostic; the A2A transport is shared directly by CLI and federation services.

- `MicrosoftGraphPageClient` streams Microsoft Graph pages using continuation-token paging; `MicrosoftGraphAuthenticationHandler` injects the OAuth bearer token for each request
- `LinkedInDmaPageClient` streams LinkedIn Member Data Portability API pages using offset-cursor paging; `LinkedInDmaAuthenticationHandler` injects the OAuth bearer token for each request
- `ILinkedInProfileClient` abstracts public LinkedIn profile lookups; `CachingLinkedInProfileClient` is the default implementation that checks `shared.db` before calling the live connector; `ApifyLinkedInProfileClient` and `LinkdApiLinkedInProfileClient` are the concrete live implementations
- `A2AClient` sends questions to configured remote Evelyn A2A endpoints

Client types are grouped in physical folders, but remain in the `Summerdawn.Evelyn.Clients` namespace.


### Pipeline

Owns the durable data-processing entry points, result models, pipeline statistics, and three stage namespaces. These types remain in the core assembly until a separate assembly would create a useful runtime or dependency boundary.

- `PipelineOrchestrator` selects configured connectors and runs their imports, conversions, and optional refinement serially; an interval repeats the complete cycle
- `ImportService` dispatches direct provider imports
- `ConversionService` dispatches resource-scoped conversions to the corresponding workers
- `RefinementService` coordinates interaction and contact refinement workers without absorbing their per-item responsibilities
- `StatsService` reports per-table database totals and pending pipeline work for the development harness

#### Import

Owns the direct-import workers that stream connector pages into `raw.db`. See the Import stage in [docs/PIPELINE.md](../../docs/PIPELINE.md#import-stage).

- `MicrosoftImportWorker` streams Microsoft Graph pages into `raw.db` one page at a time, committing each page and its checkpoint together in a single transaction
- `LinkedInImportWorker` streams LinkedIn DMA pages into `raw.db` with the same page-per-transaction checkpoint pattern; accounts for the DMA API's broken paging and error-signaled end-of-data; and filters after download for incremental imports because the DMA API does not provide data in order
- `MicrosoftImportDetails` / `LinkedInImportDetails` are the serializable checkpoint shapes stored in the `Run.DetailsJson` column
- `ImportMode` controls worker initialization (`Full`, `Incremental`, or `Resume`); `ImportRunState` tracks the run lifecycle (`Running`, `Completed`, `Faulted`)

#### Conversion

Owns the deterministic conversion pipeline from `raw.db` to `derived.db`. See the Conversion stage in [docs/PIPELINE.md](../../docs/PIPELINE.md#conversion-stage).

- `MicrosoftContactConversionWorker` / `MicrosoftContactConversionProcessor` convert one raw Microsoft contact into a source-backed contact aggregate
- `LinkedInConnectionConversionWorker` / `LinkedInConnectionConversionProcessor` create the standalone LinkedIn identity row for one raw connection
- `MicrosoftEmailConversionWorker` / `MicrosoftEmailConversionProcessor` convert one split email conversation window into a derived interaction
- `LinkedInConversationConversionWorker` / `LinkedInConversationConversionProcessor` convert one split LinkedIn conversation window into a derived interaction
- `MicrosoftEventConversionWorker` / `MicrosoftEventConversionProcessor` convert one raw calendar event into a derived interaction with deterministic participations
- `MicrosoftEmailConversationSplitter` / `LinkedInConversationSplitter` group raw messages into inactivity-bounded conversation windows

#### Refinement

Owns refinement on top of the derived graph. See the Refinement stage in [docs/PIPELINE.md](../../docs/PIPELINE.md#refinement-stage).

- `InteractionEnrichmentWorker` / `InteractionEnrichmentProcessor` enrich one interaction with summaries, attributes, and filtering flags
- `InteractionFilteringProcessor` applies deterministic relevance filtering before enrichment
- `InteractionPromptBuilder` and the `EmailInteractionPromptBuilder`, `LinkedInInteractionPromptBuilder`, and `EventInteractionPromptBuilder` specializations assemble the per-source prompt payloads
- `ContactEnrichmentWorker` / `ContactEnrichmentProcessor` enrich one contact with canonical details, objective summaries, structured attributes, and profile-excerpt notes
- `ContactDeduplicationWorker` / `ContactDeduplicationProcessor` resolve one unresolved identity via attach/promote/delete decisions
- `ContactAttributionWorker` / `ContactAttributionProcessor` attribute eligible LinkedIn contacts to a plausible first-meeting event
- `ContactRollupWorker` / `ContactRollupProcessor` roll one contact up from its visible interactions and participation provenance

### Assistant

Owns the owner-facing conversational entry point independently of the agent framework infrastructure used to implement it.

- `AssistantService` runs natural-language requests through the assistant agent and resumes provider-managed conversations through the returned `conversationId`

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

Evelyn's configuration maps to the `EvelynOptions` class and is structured as follows:

```jsonc
{
  "Evelyn": {
    "DataDirectory": "C:\\Users\\Alice\\AppData\\Local\\Summerdawn.ai\\Evelyn",
    // Refinement concurrency
    "Refinement": {
      "MaxConcurrentWorkers": 50
    },
    // Agent type routing and provider endpoint configuration
    "Agents": {
      "Types": {
        "Pipeline": {
          "Provider": "my-provider",
          "Model": "gpt-5-mini"
        },
        "Interactive": {
          "Provider": "my-provider",
          "Model": "gpt-5-mini",
          "ReasoningEffort": "Medium",
          "ReasoningOutput": "Summary"
        }
      },
      "Providers": {
        "my-provider": {
          "Type": "Responses",
          "BaseUrl": "https://myfoundryaccount.openai.azure.com/openai/v1/responses",
          "ApiKey": "ghp_Abc123",
          "MaxConcurrentSessions": 12
        },
        "my-foundry-project": {
          "Type": "FoundryProject",
          "BaseUrl": "https://myfoundryaccount.services.ai.azure.com/api/projects/default",
          "Credential": {
            "CredentialType": "ClientSecretCredential",
            "TenantId": "mytenant.com",
            "ClientId": "b2c3d4e5-f6a7-8901-bcde-f12345678901",
            "ClientSecret": "Xy9~Abc123DefGhi456JklMno789Pqr"
          },
          "MaxConcurrentSessions": 12
        }
      }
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
          "CredentialType": "ClientSecretCredential",
          "TenantId": "contoso.com",
          "ClientId": "b2c3d4e5-f6a7-8901-bcde-f12345678901",
          "ClientSecret": "123~456"
        }
      },
      "LinkedIn": {
        "UserId": "alice@contoso.com",
        "AccessToken": "ABC123"
      },
      "Apify": {
        "BaseUrl": "https://api.apify.com/v2/acts",
        "LinkedInProfileActor": "harvestapi~linkedin-profile-scraper",
        "ApiKey": "apify_api_123"
      }
    },
    // The designated remote Evelyn used by `evelyn ask --remote`
    "Remote": {
      "Endpoint": "https://evelyn.example/api/a2a",
      "Authentication": {
        "Mode": "ApiKey",
        "ApiKey": "remote-api-key"
      }
    }
  }
}
```

All settings live under the `Evelyn` key.

### Configuration Reference

#### Root

|Name|Type|Description|Example|
|----|----|-----------|-------|
|DataDirectory|`string`|Base directory for `raw.db`, `derived.db`, `shared.db`, `app.db`, and local `appsettings.json`|`"C:\Users\Alice\AppData\Local\Summerdawn.ai\Evelyn"`|

When `DataDirectory` is unset, Evelyn defaults to `%LOCALAPPDATA%\Summerdawn.ai\Evelyn` at runtime. Do not put `%LOCALAPPDATA%` in JSON — configuration does not expand environment variables. Leave the key unset to use the built-in default or set an absolute path.

#### Refinement

The settings in the `Refinement` section control the bounded-concurrency behavior of the refinement pipeline:

|Name|Type|Description|Example|
|----|----|-----------|-------|
|MaxConcurrentWorkers|`int`|Maximum number of concurrent workers allowed by each parallel refinement processor pass. Defaults to `6` as a conservative paid-key baseline for overlapping multi-second agent requests|`12`|

`MaxConcurrentWorkers` is a per-processor fan-out limit, not one shared application-wide limit. Each parallel refinement processor pass can use up to this many workers, while the provider's `MaxConcurrentSessions` setting is the preferred control for limiting concurrent agent sessions across all agent types that use that provider. Workers wait at that provider-level gate until a session is available or cancellation is requested.

#### Agents: Types

The `Agents:Types` dictionary maps each agent type to a named provider and model. The supported types are `Pipeline` for bounded data-processing agents and `Interactive` for the conversational assistant agent and federation agent. Each entry key is an `AgentType` enum name:

|Name|Type|Description|Example|
|----|----|-----------|-------|
|Provider|`string` (required)|Provider key from `Agents:Providers` to use for this agent type|`"my-provider"`|
|Model|`string` (required)|Model or deployment name to use on the configured provider|`"gpt-5-mini"`|
|ReasoningEffort|`ReasoningEffort` (optional)|Reasoning effort hint passed to the model|`"Medium"`|
|ReasoningOutput|`ReasoningOutput` (optional)|Controls whether provider reasoning content is returned and at what level|`"Summary"`|

#### Agents: Providers

The `Agents:Providers` dictionary defines named provider endpoints. Each entry key is the provider name referenced in `Agents:Types`:

|Name|Type|Description|Example|
|----|----|-----------|-------|
|Type|`AgentProviderType` (required)|Endpoint protocol — `Chat` for OpenAI-compatible chat completions, `Responses` for OpenAI Responses, or `FoundryProject` for a Foundry project endpoint|`"Responses"`|
|BaseUrl|`string` (required)|Provider root URL or full `/chat/completions` or `/responses` endpoint URL; for `FoundryProject`, the project URL ending in `/api/projects/<project>`|`"https://myfoundryaccount.openai.azure.com/openai/v1/responses"`|
|ApiKey|`string` (required for `Chat` and `Responses`)|API key for chat and Responses providers. Omit it for `FoundryProject`.|`"ghp_Abc123Xyz789Def456Ghi012Jkl345Mno"`|
|Credential|object (required only for `FoundryProject`)|Azure Identity credential configuration with a `CredentialType` and its options. Do not configure it for `Chat` or `Responses` providers.|`{ "CredentialType": "DefaultAzureCredential" }`|
|MaxConcurrentSessions|`int` (optional)|Maximum number of concurrent agent sessions for this provider. Calls wait indefinitely for an available session until their cancellation token is canceled. Omit the setting for no concurrency limit|`12`|

Only `FoundryProject` providers support `Credential`; `Chat` and `Responses` providers require `ApiKey` instead. `Credential` supports the Azure Identity credential types handled by Evelyn, including `DefaultAzureCredential`, `ManagedIdentityCredential`, `AzureCliCredential`, and `ClientSecretCredential`. Each credential is created solely from its own `Credential` subsection: `DefaultAzureCredential` uses `TenantId` and `ClientId` as its tenant and managed-identity client ID, `AzureCliCredential` uses `TenantId`, `ClientSecretCredential` requires `TenantId`, `ClientId`, and `ClientSecret`, and `ManagedIdentityCredential` uses its default options. The API uses `ManagedIdentityCredential` by default and overrides it with `AzureCliCredential` in `appsettings.Development.json`.

The appropriate `MaxConcurrentSessions` value depends on the provider's maximum throughput, the average length of a session, and the average token usage of a session. If the provider returns `429` responses, reduce this value; to increase performance, increase it gradually while monitoring for throttling.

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
|Credential|object (required)|Credential configuration with `CredentialType`; `ClientSecretCredential` additionally requires `TenantId`, `ClientId`, and `ClientSecret`|`{ "CredentialType": "ClientSecretCredential", "TenantId": "...", "ClientId": "...", "ClientSecret": "..." }`|

Microsoft Graph does not have a connector-level tenant setting. The nested `Credential` object exclusively controls credential tenant selection when its credential type supports one.

#### Connectors: LinkedIn

The settings in the `Connectors:LinkedIn` section provide credentials for LinkedIn DMA API access:

|Name|Type|Description|Example|
|----|----|-----------|-------|
|UserId|`string` (required)|LinkedIn user identifier|`"alice@contoso.com"`|
|AccessToken|`string` (required)|LinkedIn access token|`"AQVxAbcDefGhiJklMnoPqrStuVwxYz12"`|

#### Connectors: Apify

The settings in the `Connectors:Apify` section configure the Apify actor used for LinkedIn profile enrichment:

|Name|Type|Description|Example|
|----|----|-----------|-------|
|BaseUrl|`string` (optional)|Apify actor API base URL. Defaults to `"https://api.apify.com/v2/acts"`|`"https://api.apify.com/v2/acts"`|
|LinkedInProfileActor|`string` (optional)|Apify actor name for LinkedIn profile scraping. Defaults to `"harvestapi~linkedin-profile-scraper"`|`"harvestapi~linkedin-profile-scraper"`|
|ApiKey|`string` (required)|Apify API key|`"apify_api_Abc123DefGhi456JklMno789Pqr"`|

#### Remote

The `Remote` section defines the designated remote Evelyn used when a client such as the Server CLI explicitly selects remote execution. Merely configuring this section does not redirect local operations.

|Name|Type|Description|Example|
|----|----|-----------|-------|
|Endpoint|`string` (required for remote use)|Exact HTTP or HTTPS A2A endpoint, without `/message:send`|`"https://evelyn.example/api/a2a"`|
|Authentication:Mode|`AuthenticationMode`|HTTP endpoint authentication mode: `None` or `ApiKey`|`"ApiKey"`|
|Authentication:ApiKey|`string` (required when `Mode` is `ApiKey`)|API key sent in the `X-Api-Key` request header|`"remote-api-key"`|
