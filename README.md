# Evelyn

Evelyn is an ambient assistant that helps you build, maintain, and remember your personal network.

## Overview

Evelyn is an ambient assistant that helps you build, maintain, and remember your personal network. The name is a reference to John Evelyn, the famous English diarist.

Evelyn is an ambient, agent-native relationship intelligence layer that helps people maintain continuity across personal and professional networks without turning relationships into a CRM pipeline. It passively aggregates context from sources such as LinkedIn, email, calendars, contacts, and messaging platforms, then structures that information into an enriched relationship graph and searchable interaction history over time.

The goal is to reduce relational entropy: helping people remember where they know someone from, maintain weak ties over time, and increase opportunities for serendipity, collaboration, introductions, and luck.

The product is aimed at people who want to improve their networking and relationship continuity without needing to actively maintain a CRM system or live inside another application. Rather than requiring manual contact management, the system quietly builds relational context in the background while remaining accessible through natural interaction with agents and assistants. Users can also enrich or correct information with minimal friction through conversational interactions.

### Core capabilities

1. Passive relationship enrichment. Automatically aggregates and enriches relationship context from LinkedIn exports, email, calendars, contacts, messaging platforms, and lightweight annotations. The system continuously builds contextual memory and relationship understanding without requiring explicit CRM maintenance.
2. Structured interaction history. Conversations, meetings, chats, introductions, and other interactions are transformed into searchable relational memory over time. Instead of communication remaining trapped inside disconnected tools, the system builds a longitudinal interaction history that helps users recall who they spoke with, what they discussed, and how relationships evolved.
3. Ambient integration and agent-native access. Instead of creating another siloed application, relationship intelligence is surfaced directly inside the tools users already live in such as Outlook, LinkedIn overlays, browser extensions, and reminders. Relationship data is fully accessible through open APIs, MCP-style integrations, and Agent2Agent-style communication, allowing both built-in and external agents such as OpenClaw to query, enrich, and act on relationship context naturally and conversationally.
4. Privacy-focused and user-owned. Sensitive interaction data remains under user control rather than locking data into another SaaS platform, while federation and sharing capabilities allow users to selectively expose limited relationship metadata to trusted peers or groups. The system is designed around privacy boundaries between raw data, confidential enrichment, shareable relationship metadata, and public information.
5. Low-friction conversational interaction. Users can actively enrich, query, and interact with their relationship graph through natural language rather than forms or manual CRM workflows. Casual conversational updates such as "I had coffee with Marco" or "Who do I know in London interested in AI?" become first-class interactions with the system.
6. Proactive continuity and serendipity support. The system gently nudges users about dormant but valuable relationships, potential introductions, or people relevant to current goals, helping reduce accidental disconnection without turning networking into a sales workflow.
7. Trusted-circle network augmentation. Users can optionally share limited relationship metadata with trusted friends or groups in order to make extended networks less opaque and surface potentially useful introductions, expertise, or opportunities. Federation and query-sharing capabilities allow relationship intelligence to extend across trusted circles while keeping sensitive and raw interaction data under user control.

### Core principles

- Relationships are not sales leads.
- The system augments human memory rather than replacing human judgment.
- Existing workflows should be enriched rather than replaced.
- Users are never forced to live inside the product.
- Relationship data should remain portable and user-owned.
- AI should assist with maintaining relationships, not automate relationships themselves.

### Use cases

Concrete end-user and federation scenarios live in [USECASES.md](USECASES.md).

### Competition

Existing relationship intelligence tools such as Mesh, Dex, Affinity, Rings AI, LeadDelta, and Covve are primarily standalone CRM or relationship-management products optimized for sales, recruiting, or structured contact tracking. While some expose AI features, synchronization capabilities, or limited APIs, they generally expect users to actively work inside their application and are not designed as open, agent-native relational infrastructure.

In contrast, Evelyn is an ambient, agent-native relationship intelligence layer that integrates into the tools people already use instead of replacing them. Through open APIs, MCP-style integrations, and Agent2Agent-style interaction, agents can directly read, enrich, query, and act on relationship context inside Outlook, LinkedIn, browser extensions, and personal assistants.

Unlike personal CRM tools such as Monica, which focus on being the CRM itself, Evelyn focuses on the intelligence and integration layer. Such systems can still be used as storage backends, but the value comes from portable graph enrichment, proactive relationship intelligence, and deep integration into the agent ecosystem rather than another standalone app or silo.

## Data ingestion pipeline

The pipeline that turns raw Outlook and LinkedIn data into a clean, queryable relationship graph is described in [PIPELINE.md](PIPELINE.md). It runs in five stages — Ingest, Collate, Enrich, Build, and Publish — keeping all sensitive and raw data local and only pushing clean metadata online.

## Development

### Local data directory

All per-user runtime data lives in `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\`:

| File | Purpose |
|---|---|
| `evelyn.db` | Raw ingest database (contacts, emails, calendar, LinkedIn) |
| `evelyn.enriched.db` | Enriched query database used by the agent |
| `appsettings.json` | Local configuration overrides (API keys, endpoint, etc.) |

The enriched database path is the default value of `Evelyn:DatabasePath` in configuration. Override it in `appsettings.json` if needed.

### Configuration and API keys

The Dashboard and DevHarness both automatically load `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json` as the first configuration source. This means you can place your local API keys and any setting overrides there without modifying any file tracked by Git.

A minimal `appsettings.json` for running against [OpenRouter](https://openrouter.ai) looks like:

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

### Running the DevHarness

```bash
dotnet run --project src/Summerdawn.Evelyn.DevHarness
```

Type a natural-language question at the prompt (e.g. *"Who have I emailed most in the last 3 months?"*) and press Enter to validate that the agent can query the enriched database and return a response.

### Running the Dashboard

```bash
dotnet run --project src/Summerdawn.Evelyn.Dashboard
```

Open the URL printed to the console. Type a question in the chat input and press **Ctrl+Enter** or **Shift+Enter** to send. A response confirms the full stack — Blazor → `QueryService` → `AIAgentFactory` → OpenRouter → SQLite — is working end to end.
