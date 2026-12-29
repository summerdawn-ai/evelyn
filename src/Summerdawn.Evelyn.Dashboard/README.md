# Summerdawn.Evelyn.Dashboard

Client-side chat and federation settings for Evelyn. The Server embeds the compiled TypeScript, styles and HTML in its assembly and serves them through Kestrel. A published executable needs no Node.js installation or separate web directory.

## Overview

The dashboard uses browser APIs for navigation, storage and HTTP. The client in `client/api.ts` sends chat requests to `/api/agent` and reads incremental AG-UI events over SSE. Marked renders Markdown and DOMPurify sanitizes the result. Styles and Lucide symbols ship locally.

The **Settings** gear opens federation grants and peers. Each has a list, add and edit pages, and delete confirmation. Administrators can copy a grant API key and validate peer endpoints and keys before saving.

## Usage

Run the [Server CLI](../Summerdawn.Evelyn.Server/README.md#usage) from the repository root.

```bash

# Run both
dotnet run --project src/Summerdawn.Evelyn.Server -- serve

# Run only the dashboard
dotnet run --project src/Summerdawn.Evelyn.Server -- serve dashboard --api http://localhost:5002/
```

### Chat

Open the URL printed to the console. Type a question in the chat input and press **Enter** or **Ctrl+Enter** to send, or **Shift+Enter** to add a new line.

An animated `...` indicates that Evelyn is working. While working, the dashboard may show intermediate assistant messages, tool calls - such as checking the database - and expandable reasoning summaries. The final answer appears as a regular message and is rendered as Markdown. Use the stop button to cancel an active response.

### Conversations

You can ask follow-up questions within the same conversation. Use the **New conversation** button to clear the current chat and begin a fresh conversation.

The Dashboard saves the active conversation in your browser. Closing the browser or navigating away does not normally remove the active conversation. When you later return to the Dashboard at the same address in the same browser, it restores that conversation and can continue it when you send a follow-up.

Clearing saved site data removes the browser's copy and thread ID, not the history in Evelyn's application storage. Opening the dashboard from a different browser, browser account, or device starts with a separate conversation.

## Configuration

The dashboard reads `Api:BaseUrl` from the Server's runtime `/appsettings.json`. By default it uses the browser origin. Pass `--api` to `serve dashboard` for a separate API. A loopback API address is ignored when accessing the dashboard through a public tunnel.

The browser keeps the API key in session storage and the conversation in local storage. Both are scoped to the dashboard origin.

## Development

Install the .NET 10 SDK and Node.js 24 with npm. Building the Server restores locked dependencies with `npm ci`, checks TypeScript and bundles the assets with esbuild. Rebuild and restart the Server to pick up changes. For a client-only check, run `npm ci` followed by `npm run build` in this directory.

See the [packaging and parity report](../../docs/analysis/2026-12-29-dashboard.md) for the Playwright scenarios and release measurements.
