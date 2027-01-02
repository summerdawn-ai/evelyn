# Summerdawn.Evelyn.Dashboard

Client-side chat and federation settings for Evelyn. The Dashboard runs as a standalone ASP.NET Core application or as part of the Server. Both hosts serve the same embedded HTML, CSS and compiled TypeScript. A published executable needs no Node.js installation or separate web directory.

## Overview

The dashboard uses browser APIs for navigation, storage and HTTP. The client in [Components/api.ts](Components/api.ts) sends chat requests to `/api/agent` and reads incremental AG-UI events over SSE. Marked renders Markdown and DOMPurify sanitizes the result. Styles and Lucide symbols ship locally.

The **Settings** gear opens federation grants and peers. Each has a list, add and edit pages, and delete confirmation. Administrators can copy a grant API key and validate peer endpoints and keys before saving.

## Usage

In Visual Studio, open `Evelyn.slnx`, set `Summerdawn.Evelyn.Dashboard` as the startup project and press **F5**. The [launch profile](Properties/launchSettings.json) opens `http://localhost:5000/` and points the browser at the [API](../Summerdawn.Evelyn.Api/README.md) on port 5001. Start the API separately to use chat and settings.

From the repository root, run these commands in separate terminals.

```bash
dotnet run --project src/Summerdawn.Evelyn.Api
dotnet run --project src/Summerdawn.Evelyn.Dashboard
```

The [Server CLI](../Summerdawn.Evelyn.Server/README.md#usage) can also host the Dashboard.

```bash
# Run both on one origin
dotnet run --project src/Summerdawn.Evelyn.Server -- serve

# Run only the dashboard against an existing API
dotnet run --project src/Summerdawn.Evelyn.Server -- serve dashboard --api http://localhost:5001/
```

### Chat

Open the URL printed to the console. Type a question in the chat input and press **Enter** or **Ctrl+Enter** to send, or **Shift+Enter** to add a new line.

An animated `...` indicates that Evelyn is working. While working, the dashboard may show intermediate assistant messages, tool calls - such as checking the database - and expandable reasoning summaries. The final answer appears as a regular message and is rendered as Markdown. Use the stop button to cancel an active response.

### Conversations

You can ask follow-up questions within the same conversation. Use the **New conversation** button to clear the current chat and begin a fresh conversation.

The Dashboard saves the active conversation in your browser. Closing the browser or navigating away does not normally remove the active conversation. When you later return to the Dashboard at the same address in the same browser, it restores that conversation and can continue it when you send a follow-up.

Clearing saved site data removes the browser's copy and thread ID, not the history in Evelyn's application storage. Opening the dashboard from a different browser, browser account, or device starts with a separate conversation.

## Configuration

The standalone Dashboard requires an absolute HTTP or HTTPS API address. Set `Api__BaseUrl` in the launch profile or pass `--Api:BaseUrl` on the command line. The combined Server uses the browser origin by default.

```bash
dotnet run --project src/Summerdawn.Evelyn.Dashboard -- --Api:BaseUrl http://localhost:5002/
```

The browser reads the address from `/appsettings.json` at runtime. A loopback API address is ignored when accessing the dashboard through a public tunnel.

The browser keeps the API key in session storage and the conversation in local storage. Both are scoped to the dashboard origin.

## Development

Use the .NET 10 SDK and rebuild the host after edits. Keep the layout in [wwwroot/index.html](wwwroot/index.html), styles in `wwwroot/css` and icons in `wwwroot/resources`. TypeScript in `Components` clones HTML templates, fills in data and attaches event handlers.

[Summerdawn.Evelyn.Dashboard.targets](Summerdawn.Evelyn.Dashboard.targets) uses the native TypeScript compiler and esbuild from NuGet to check types and bundle the client. The Dashboard embeds the HTML and generated bundles in its assembly. [MapEvelynDashboard](DependencyInjection/WebApplicationExtensions.cs) serves them in both hosts. No Node.js or npm installation is required.

On first build, MSBuild downloads the pinned Marked and DOMPurify modules, licenses and type declarations (including Trusted Types) from jsDelivr into this project's ignored `obj/vendor` directory. It verifies the SHA-256 hashes before use and downloads only missing or changed files. To prepare an offline build, run `dotnet restore` and `dotnet msbuild src/Summerdawn.Evelyn.Dashboard -t:RestoreDashboard` while connected, then use `dotnet build --no-restore`. The running dashboard makes no CDN requests.
