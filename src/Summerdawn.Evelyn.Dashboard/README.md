# Summerdawn.Evelyn.Dashboard

Blazor WebAssembly chat interface for Evelyn. Sends questions to the API and renders the markdown-formatted responses.

## Overview

The Dashboard is a purely client-side Blazor WebAssembly app. It has no server-side logic of its own; all API communication goes through `EvelynApiClient` in `Services/`, which posts natural-language questions to the Evelyn API, carries the current `conversationId` when present, and renders the markdown-formatted responses using Markdig. Chat history is persisted in the browser so reopening the app restores the existing threads for the current profile.

The **Sharing** link opens API-backed share-grant and peer administration. It lists grants and peers, adds, edits, and deletes each type, explicitly retrieves grant API keys for administrators, and lets administrators review and edit peer API keys while validating peer endpoint/key pairs through the API before saving them. Share-grant tool calls in chat render as ordinary tool activity rather than policy cards.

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
- **AG-UI over SSE** — incremental agent events and answer text
- **Markdig** — markdown rendering for agent responses

## Configuration

| Key | Default | Description |
|---|---|---|
| `Api:BaseUrl` | *(host base address)* | Base URL of the Evelyn API. Set this when the API runs on a different host or port. |

By default the Dashboard sends requests back to its own host base address, which works when the API and Dashboard share a host. Set `Api:BaseUrl` in `appsettings.json` to point at a separate API instance.

For local development, `wwwroot/appsettings.Development.json` can override the API base URL. Static Web Apps do not use that file at runtime.

## Usage

Start the API first, then the Dashboard:

```bash
dotnet run --project src/Summerdawn.Evelyn.Api
dotnet run --project src/Summerdawn.Evelyn.Dashboard
```

Open the URL printed to the console. Type a question in the chat input and press **Enter** or **Ctrl+Enter** to send, or **Shift+Enter** to add a new line.

An animated `...` indicates that Evelyn is working. While working, the dashboard may show intermediate messages as well as tool calls - such as checking the database - and expandable reasoning summaries. The final answer appears as a regular message and is rendered as Markdown.

Use the **＋** button to insert a divider and begin a fresh thread. If the API says the current conversation no longer exists, the dashboard starts a new thread and retries the same question.

### Sessions

The Dashboard saves conversations in your browser. If you open the Dashboard in multiple tabs of the same browser, those tabs share the same saved conversations and are not intended for simultaneous use. Opening it in another browser, browser account, or device starts with separate conversations.

Closing the browser or navigating away does not normally remove your conversations. When you later return to the Dashboard at the same address in the same browser, it restores your previous conversations and can continue the active one when you send a follow-up.

Conversation history is lost when you clear the browser's saved site data, use a private-browsing session, or open the Dashboard from a different browser, browser account, or device.

## Development

- `EvelynApiClient` in `Services/` is the only coupling point to the API. All API communication goes through it.
- The Dashboard is purely client-side; do not add server-side logic here.
