# Manual Test Data

This directory contains a minimal synthetic Evelyn database set for manual exploratory validation. All contacts, interactions, grants, peers, and credentials in these files are fictional.

The checked-in database set contains:

- `raw.db` with synthetic raw LinkedIn and Microsoft data awaiting conversion;
- `derived.db` with synthetic contacts and interactions;
- `shared.db` with synthetic cached public profiles;
- `app.db` with federation grants and peers.

The scripts in `Scripts` contain the synthetic rows used to populate the databases.

## Configuration

The configuration is loaded from the `appsettings.json` file in this directory.

To add the missing configuration settings, run these commands from the repository root:

```powershell
$env:Evelyn__DataDirectory = "C:\absolute\path\to\evelyn\tests\Summerdawn.Evelyn.Tests\Resources\AppData"
$env:Evelyn__Agents__Providers__FoundryProject__BaseUrl = "https://.../api/projects/default"
$env:Evelyn__Agents__Providers__FoundryProject__Credential__TenantId = "..."
$env:Evelyn__Agents__Providers__FoundryProject__Credential__ClientId = "..."
$env:Evelyn__Agents__Providers__FoundryProject__Credential__ClientSecret = "..."
```

Replace the example paths and values with the real absolute paths and Foundry credentials.

## Usage

To use this test data with the Server or DevHarness CLI, pass the settings file with `--settings`:

```powershell
$settings = "C:\absolute\path\to\evelyn\tests\Summerdawn.Evelyn.Tests\Resources\AppData\appsettings.json"
```

For example, start the API or run a DevHarness command:

```powershell
dotnet run --project src/Summerdawn.Evelyn.Server -- serve api --settings $settings
dotnet run --project src/Summerdawn.Evelyn.DevHarness -- <command> --settings $settings
```

The normal API authentication rules still apply. If the effective configuration contains an `ApiKey`, clients must send it in the `X-Api-Key` header; otherwise the user-facing endpoints allow anonymous access.
