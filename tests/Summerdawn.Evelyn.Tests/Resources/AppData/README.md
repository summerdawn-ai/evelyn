# Manual Test Data

This directory contains a minimal synthetic Evelyn database set for manual exploratory validation. All contacts, interactions, grants, peers, and credentials in these files are fictional.

The checked-in database set contains:

- `raw.db` with synthetic raw LinkedIn and Microsoft data awaiting conversion;
- `derived.db` with synthetic contacts and interactions;
- `app.db` with federation grants and peers.

The scripts in `Scripts` contain the synthetic rows used to populate the databases.

## Configuration

Pass the `appsettings.json` file in this directory with `--settings` to configure the provider and select the fixture data directory.

### 1. Configure the Foundry Provider

```powershell
$settings = "C:\absolute\path\to\evelyn\tests\Summerdawn.Evelyn.Tests\Resources\AppData\appsettings.json"
```

Replace the example path with the absolute path to your copy of `appsettings.json`. Set the Foundry provider environment variables indicated in that file.

### 2. Select the Fixture Data Directory

Set `Evelyn__DataDirectory` to the absolute path of this directory:

```powershell
$env:Evelyn__DataDirectory = "C:\absolute\path\to\evelyn\tests\Summerdawn.Evelyn.Tests\Resources\AppData"
```

Replace the example path with the real absolute path to this directory. Keep `$settings` and `Evelyn__DataDirectory` set in the same PowerShell session when running the commands below.

## Usage

Pass the settings file to the Server or DevHarness CLI with `--settings`:

```powershell
dotnet run --project src/Summerdawn.Evelyn.Server -- serve api --settings $settings
dotnet run --project src/Summerdawn.Evelyn.DevHarness -- <command> --settings $settings
```

The normal API authentication rules still apply. If the effective configuration contains an `ApiKey`, clients must send it in the `X-Api-Key` header; otherwise the user-facing endpoints allow anonymous access.
