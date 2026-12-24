# Manual Test Data

This directory contains a minimal synthetic Evelyn database set for manual exploratory validation. All contacts, interactions, grants, peers, and credentials in these files are fictional.

The checked-in database set contains:

- `raw.db` with synthetic raw LinkedIn and Microsoft data awaiting conversion;
- `derived.db` with synthetic contacts and interactions;
- `app.db` with federation grants, peers, and empty conversation tables.

The scripts in `Scripts` contain the synthetic rows used to populate the databases.

## Setup

From the repository root, copy this folder to a new directory outside the repository.

```powershell
$evelynPath = "C:\MyPath\Evelyn"
Copy-Item -Recurse .\tests\Summerdawn.Evelyn.Tests\Resources\AppData $evelynPath
```

## Configuration

### 1. Set the Fixture Data Directory

In the same PowerShell session, point Evelyn at the copied databases and settings file.

```powershell
$settings = Join-Path $evelynPath "appsettings.json"
$env:Evelyn__DataDirectory = $evelynPath
```

### 2. Configure a Provider

Configure the provider you want to use with this data. For example, to use a Microsoft Foundry project with a client secret, run the following command. It saves the credentials in the copied settings file.

```powershell
evelyn config provider add Default --settings $settings `
    --type FoundryProject `
    --base-url "https://<resource>.services.ai.azure.com/api/projects/<project>" `
    --credential "Type=ClientSecretCredential" `
                 "TenantId=<tenant-id>" `
                 "ClientId=<client-id>" `
                 "ClientSecret=$env:AZURE_CLIENT_SECRET"
```

Alternatively, use environment variables.

```powershell
$env:Evelyn__Agents__Providers__Default__Type = "FoundryProject"
$env:Evelyn__Agents__Providers__Default__BaseUrl = "https://<resource>.services.ai.azure.com/api/projects/<project>"
$env:Evelyn__Agents__Providers__Default__Credential__Type = "ClientSecretCredential"
$env:Evelyn__Agents__Providers__Default__Credential__TenantId = "<tenant-id>"
$env:Evelyn__Agents__Providers__Default__Credential__ClientId = "<client-id>"
$env:Evelyn__Agents__Providers__Default__Credential__ClientSecret = $env:AZURE_CLIENT_SECRET
```

Both examples assume `AZURE_CLIENT_SECRET` is already set in the PowerShell session.

## Usage

Pass the settings file with `--settings` when you run Evelyn.

```powershell
# Start the server with the API and Blazor dashboard
dotnet run --project src/Summerdawn.Evelyn.Server -- serve --settings $settings

# Ask a question using the Evelyn CLI
dotnet run --project src/Summerdawn.Evelyn.Server -- ask "Who does Alice Example work for?" --settings $settings

# List federation peers using the DevHarness
dotnet run --project tools/Summerdawn.Evelyn.DevHarness -- federation-list-peers --settings $settings
```
