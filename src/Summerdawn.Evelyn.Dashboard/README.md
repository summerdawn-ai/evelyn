# Summerdawn.Evelyn.Dashboard

Blazor WebAssembly chat interface for Evelyn. Sends questions to the API and renders the markdown-formatted responses.

## Overview

The Dashboard is a purely client-side Blazor WebAssembly app. It has no server-side logic of its own; all API communication goes through `EvelynApiClient` in `Services/`, which posts natural-language questions to the Evelyn API, carries the current `conversationId` when present, and renders the markdown-formatted responses using Markdig. The active chat is persisted in the browser so reopening the app restores it.

The **Settings** gear opens the full-page settings experience. Federation settings contain separate Grants and Peers pages, with dedicated add/edit pages, delete confirmation, API-key display for newly created grants, and peer endpoint/key validation before saving.

### Project Structure

```text
Summerdawn.Evelyn.Dashboard/
├── Components/    # Blazor components and pages
├── Services/      # EvelynApiClient — the only coupling point to the API
├── Program.cs     # Application entry point and service registration
└── wwwroot/       # Global, shared, and static assets
```

### Key Technologies

- **.NET 10** — target framework
- **Blazor WebAssembly** — client-side UI framework
- **AG-UI over SSE** — incremental agent events and answer text
- **Markdig** — markdown rendering for agent responses
- **Lucide SVG icons** — locally bundled symbols rendered without a runtime package or CDN

## Usage

It is easiest to run the API and the Dashboard through the [Server CLI](../Summerdawn.Evelyn.Server/README.md#usage):

```bash

# Run both
dotnet run --project src/Summerdawn.Evelyn.Server -- serve

# Run only the dashboard
dotnet run --project src/Summerdawn.Evelyn.Server -- serve dashboard --api http://localhost:5002/
```

To run the Dashboard directly instead:

```bash
dotnet run --project src/Summerdawn.Evelyn.Dashboard
```

When running directly, start the API first, then the Dashboard.

### Chat

Open the URL printed to the console. Type a question in the chat input and press **Enter** or **Ctrl+Enter** to send, or **Shift+Enter** to add a new line.

An animated `...` indicates that Evelyn is working. While working, the dashboard may show intermediate assistant messages, tool calls - such as checking the database - and expandable reasoning summaries. The final answer appears as a regular message and is rendered as Markdown. Use the stop button to cancel an active response.

When you ask to see a contact’s details, Evelyn can show a contact card in the chat above the answer. If several people match, Evelyn asks you to choose one first.

### Conversations

You can ask follow-up questions within the same conversation. If the API says the current conversation no longer exists, the dashboard starts a new thread and retries the same question. Use the **New conversation** button to clear the current chat and begin a fresh conversation.

The Dashboard saves the active conversation in your browser. Closing the browser or navigating away does not normally remove the active conversation. When you later return to the Dashboard at the same address in the same browser, it restores that conversation and can continue it when you send a follow-up.

Conversation history is lost when you clear the browser's saved site data. Opening the dashboard from a different browser, browser account, or device starts with a separate conversation.

## Configuration

These are browser-application settings, not Evelyn host settings. Blazor WebAssembly loads them from the static `wwwroot/appsettings.json` files in the browser. They are not read from Evelyn's local application-data settings or from host environment variables. When the Server CLI hosts the dashboard, it supplies the browser settings dynamically for that invocation.

| Key | Default | Description |
|---|---|---|
| `Api:BaseUrl` | *(host base address)* | Base URL of the Evelyn API. Set this when the API runs on a different host or port. |

By default the Dashboard sends requests back to its own host base address, which works when the API and Dashboard share a host. Set `Api:BaseUrl` in the dashboard's browser `appsettings.json` to point at a separate API instance.

For local development, `wwwroot/appsettings.Development.json` can override the API base URL. Static Web Apps do not use that file at runtime.
