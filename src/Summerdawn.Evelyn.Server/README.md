# Summerdawn.Evelyn.Server

User-facing command-line host for running and operating Evelyn.

## Overview

A command-line interface that hosts Evelyn API and dashboard, runs the pipeline, and provides setup and management functionality.

### Key Technologies

- **.NET 10** — target framework
- **DotMake.CommandLine** — attribute-based command-line parsing and invocation

## Usage

Initialize the default local data directory, including missing databases and a minimal settings file:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- init
```

To initialize a specific directory, pass `--directory`. Existing databases and `appsettings.json` are left unchanged:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- init --directory C:\EvelynData
```

When initialization uses `--directory`, supply `--settings C:\EvelynData\appsettings.json` to subsequent commands, for example:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- serve --settings C:\EvelynData\appsettings.json
```

Run the API and dashboard on one host:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- serve
```

Run only one surface:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- serve api
dotnet run --project src/Summerdawn.Evelyn.Server -- serve dashboard --api http://localhost:5002/
```

The Server starts at port `5002` and selects the next available port when no `--port` is supplied. An explicit port fails if it is already in use:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- serve --port 1234
```

`serve` serves the dashboard and API from the same origin, so the dashboard uses relative API URLs and remains compatible with reverse proxies and Cloudflared tunnels. `serve dashboard` requires `--api` because its API is hosted by a separate process.

Supply an explicit configuration file with `--settings <path>`. The Server reports the selected listening URL and the discovered API endpoints after startup.

## Configuration

Evelyn settings live under the `Evelyn` key and are documented in the corresponding section of the [Core project README](../Summerdawn.Evelyn/README.md#configuration).

### Configuration Precedence

The server uses [.NET Configuration providers](https://learn.microsoft.com/en-us/dotnet/core/extensions/configuration) to load settings from multiple sources in a specific order, with later sources overriding earlier ones:

1. **Embedded default settings** - Built-in defaults embedded in the application, unless skipped with `--no-default-settings`
2. **Content-directory settings files** - Settings files provided by the host, when present
3. **Application-data settings file** - `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`, if present and no explicit settings files are supplied
4. **Explicit settings files** - Additional settings files specified with the `--settings` option, in argument order
5. **Environment variables** - System or process environment variables
6. **Verbose logging settings** - Embedded logging settings, when `--verbose` is specified

### File Logging

File logging is disabled by default. To enable it, set `Logging:File:LogLevel:Default` to `Information`, `Warning`, or another desired level. The configured output directory is created automatically if file logging is enabled, and each run that emits an enabled log entry gets a timestamped file such as `evelyn-2026-08-09T15-13-19.8860000+02-00.log` in the `Logs` subdirectory of Evelyn's configured data directory. The default data directory is `%LOCALAPPDATA%\Summerdawn.ai\Evelyn`, but `Evelyn:DataDirectory` can point elsewhere. Set `Logging:File:OutputDirectory` to override the logs directory. The default filename can be overridden with Karambolo's normal `Logging:File:Files` setting, for example `{ "Files": [ { "Path": "custom.log" } ] }`. This uses the lightweight, dependency-free Karambolo Microsoft logging provider; it intentionally does not add custom retention or rotation behavior.
