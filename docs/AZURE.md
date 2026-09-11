# Azure Deployment

This document describes how to manually reproduce the Azure demo deployment for Evelyn — the API, the dashboard, and the SQLite database files — without CI/CD infrastructure. It is the authoritative reference for what was set up during the initial provisioning session.

## Overview

| Component | Azure Resource Type | Name |
|---|---|---|
| API | App Service (Linux) | `app-summerdawn-evelyn-api` |
| Dashboard | Static Web App | `stapp-summerdawn-evelyn-website` |
| Database files | Azure File Share | `stsummerdawnevelyn / evelyn-data` |
| App Service Plan | App Service Plan (B1 Linux) | `asp-summerdawn-core` (shared, in `rg-summerdawn-core`) |
| Resource Group | Resource Group | `rg-summerdawn-evelyn` |

All resources are in the **Paid Subscription**, region **Switzerland North**, except the Static Web App which is in **West Europe** (Static Web Apps have limited region availability).

---

## Step 1: Create the Resource Group

```bash
az group create --name rg-summerdawn-evelyn --location switzerlandnorth
```

---

## Step 2: Create the Storage Account and File Share

```bash
az storage account create \
  --name stsummerdawnevelyn \
  --resource-group rg-summerdawn-evelyn \
  --location switzerlandnorth \
  --sku Standard_LRS \
  --kind StorageV2 \
  --allow-blob-public-access false \
  --min-tls-version TLS1_2 \
  --https-only true

az storage share-rm create \
  --resource-group rg-summerdawn-evelyn \
  --storage-account stsummerdawnevelyn \
  --name evelyn-data \
  --quota 100 \
  --enabled-protocols SMB
```

### Storage Account Settings

| Setting | Value |
|---|---|
| Name | `stsummerdawnevelyn` |
| Resource group | `rg-summerdawn-evelyn` |
| Location | Switzerland North |
| SKU | Standard LRS |
| Kind | StorageV2 |
| HTTPS only | Yes |
| Min TLS | 1.2 |
| Public blob access | Disabled |
| File share name | `evelyn-data` |
| File share quota | 100 GB |
| Protocol | SMB |

---

## Step 3: Create the API App Service

The API uses the **shared** App Service plan in `rg-summerdawn-core`. Get its resource ID first:

```bash
PLAN_ID=$(az appservice plan show \
  -g rg-summerdawn-core \
  -n asp-summerdawn-core \
  --query id -o tsv)

az webapp create \
  --resource-group rg-summerdawn-evelyn \
  --plan "$PLAN_ID" \
  --name app-summerdawn-evelyn-api \
  --runtime 'DOTNETCORE:10.0' \
  --https-only true
```

### API App Service Settings

| Setting | Value |
|---|---|
| Name | `app-summerdawn-evelyn-api` |
| Resource group | `rg-summerdawn-evelyn` |
| App Service plan | `asp-summerdawn-core` (in `rg-summerdawn-core`) |
| Runtime | .NET 10 Linux |
| HTTPS only | Yes |
| Default hostname | `app-summerdawn-evelyn-api.azurewebsites.net` |

---

## Step 4: Mount Azure Files into the API

```bash
KEY=$(az storage account keys list \
  --resource-group rg-summerdawn-evelyn \
  --account-name stsummerdawnevelyn \
  --query "[0].value" -o tsv)

az webapp config storage-account add \
  --resource-group rg-summerdawn-evelyn \
  --name app-summerdawn-evelyn-api \
  --custom-id evelyn-data \
  --storage-type AzureFiles \
  --account-name stsummerdawnevelyn \
  --share-name evelyn-data \
  --access-key "$KEY" \
  --mount-path /home/evelyn-data
```

### File Share Mount Settings

| Setting | Value |
|---|---|
| Custom ID | `evelyn-data` |
| Storage type | AzureFiles (SMB) |
| Storage account | `stsummerdawnevelyn` |
| Share name | `evelyn-data` |
| Mount path | `/home/evelyn-data` |

In the portal this is visible under:  
**App Service → Configuration → Path mappings → Storage mounts**

---

## Step 5: Configure API App Settings

```bash
az webapp config appsettings set \
  --resource-group rg-summerdawn-evelyn \
  --name app-summerdawn-evelyn-api \
  --settings \
    Evelyn__DataDirectory=/home/evelyn-data \
    Evelyn__Agents__Providers__Foundry__BaseUrl=<foundry-endpoint> \
    Evelyn__Agents__Providers__Foundry__ApiKey=<foundry-api-key> \
    ApiKey=<api-key-for-inbound-requests>
```

### Required App Settings

| Setting | Description |
|---|---|
| `Evelyn__DataDirectory` | Path where the API reads SQLite files. Must match the mount path: `/home/evelyn-data` |
| `Evelyn__Agents__Providers__Foundry__BaseUrl` | Azure AI Foundry endpoint URL |
| `Evelyn__Agents__Providers__Foundry__ApiKey` | Azure AI Foundry API key |
| `ApiKey` | Inbound API key that clients must supply as `X-Api-Key` header. Leave empty to disable auth. |

The `appsettings.json` in the API project contains the non-secret defaults (logging, agent type/model, etc.) and is deployed with the app. Secrets are always set via App Service app settings (environment variables).

In the portal: **App Service → Configuration → Application settings**

---

## Step 6: Upload the Derived Database to Azure Files

The API serves local queries and federation. Upload `derived.db` for the relationship graph and `app.db` for federation grants and configured peers. `raw.db` and `shared.db` are only used during import, conversion, and enrichment — those operations run locally on a developer machine, not in Azure.

Upload `derived.db` and `app.db`:

```bash
az storage file upload \
  --account-name stsummerdawnevelyn \
  --share-name evelyn-data \
  --source "<local-path-to-derived.db>" \
  --path derived.db \
  --account-key "$KEY"

az storage file upload \
  --account-name stsummerdawnevelyn \
  --share-name evelyn-data \
  --source "<local-path-to-app.db>" \
  --path app.db \
  --account-key "$KEY"
```

After uploading, the file will be accessible inside the App Service at:
- `/home/evelyn-data/derived.db`
- `/home/evelyn-data/app.db`

To view the file in the portal:  
**Storage account → File shares → evelyn-data**

---

## Step 7: Create the Dashboard Static Web App

```bash
az staticwebapp create \
  --name stapp-summerdawn-evelyn-website \
  --resource-group rg-summerdawn-evelyn \
  --location westeurope \
  --sku Free
```

### Static Web App Settings

| Setting | Value |
|---|---|
| Name | `stapp-summerdawn-evelyn-website` |
| Resource group | `rg-summerdawn-evelyn` |
| Location | West Europe |
| SKU | Free |
| Default hostname | `<auto-generated>.azurestaticapps.net` |

---

## Step 8: Set Up GitHub Action Secrets

Two GitHub Actions workflows handle deployments automatically. They require the following secrets in the `summerdawn-ai/evelyn` GitHub repository under **Settings → Secrets and variables → Actions**:

| Secret | Usage | How to Get |
|---|---|---|
| `AZURE_CREDENTIALS` | Used by the API workflow to authenticate with Azure | See below |
| `AZURE_EVELYN_SWA_DEPLOY_TOKEN` | Used by the dashboard workflow to deploy to the Static Web App | See below |

### Getting `AZURE_CREDENTIALS`

If no service principal exists yet, create one and save the output as the secret:

```bash
az ad sp create-for-rbac \
  --name "github-summerdawn-deploy" \
  --role contributor \
  --scopes /subscriptions/<your-subscription-id> \
  --sdk-auth
```

If the service principal `github-summerdawn-deploy` already exists, do **not** recreate it. Instead, create a new client secret for it:

```bash
# Get the app ID of the existing SP
APP_ID=$(az ad sp list --display-name "github-summerdawn-deploy" --query "[0].appId" -o tsv)

# Add a new client secret (note the value shown only once — save it immediately)
az ad app credential reset \
  --id "$APP_ID" \
  --append \
  --display-name "github-actions-$(date +%Y%m)"
```

In both cases, the `AZURE_CREDENTIALS` secret must be a JSON object in this shape:

```json
{
  "clientId": "00000000-0000-0000-0000-000000000000",
  "clientSecret": "your-client-secret-value",
  "subscriptionId": "00000000-0000-0000-0000-000000000000",
  "tenantId": "00000000-0000-0000-0000-000000000000"
}
```

Copy the entire JSON into the `AZURE_CREDENTIALS` secret. The `--sdk-auth` flag produces this format directly. If you rotated a secret with `credential reset`, build the JSON manually using the existing `clientId`/`subscriptionId`/`tenantId` values and the new `clientSecret`.

### Getting `AZURE_EVELYN_SWA_DEPLOY_TOKEN`

```bash
az staticwebapp secrets list \
  --name stapp-summerdawn-evelyn-website \
  --resource-group rg-summerdawn-evelyn \
  --query properties.apiKey -o tsv
```

Copy the token value into the `AZURE_EVELYN_SWA_DEPLOY_TOKEN` secret.

---

## GitHub Actions Workflows

| Workflow | File | Trigger | What It Does |
|---|---|---|---|
| API | `.github/workflows/deploy-evelyn-api-app.yml` | Push to `main` touching API or core sources, or manual | `dotnet publish` + `az webapp deploy` zip to `app-summerdawn-evelyn-api` |
| Dashboard | `.github/workflows/deploy-evelyn-blazor-swa.yml` | Push to `main` touching dashboard sources, or manual | `dotnet publish` Blazor WASM + `Azure/static-web-apps-deploy` to `stapp-summerdawn-evelyn-website` |

To trigger manually: **GitHub → Actions → select workflow → Run workflow**.

### Why the Workflows Use Different Auth

- **API workflow**: uses `AZURE_CREDENTIALS` (service principal) because it runs `az webapp deploy`
- **Dashboard workflow**: uses `AZURE_EVELYN_SWA_DEPLOY_TOKEN` (Static Web App deployment token) because the `Azure/static-web-apps-deploy` action talks directly to the SWA deployment API without needing Azure RBAC

---

## Dashboard Configuration

The dashboard is a Blazor WebAssembly app. It reads its API base URL from static config files at startup:

| File | Purpose |
|---|---|
| `src/Summerdawn.Evelyn.Dashboard/wwwroot/appsettings.json` | Deployed with the app. Points at the Azure API URL. |
| `src/Summerdawn.Evelyn.Dashboard/wwwroot/appsettings.Development.json` | Local development override. Points at `http://localhost:5001/`. Not deployed. |

`appsettings.Development.json` is only picked up locally. Static Web Apps have no runtime and cannot use environment variables to override config at runtime.

---

## Manual CLI Deployment (Without GitHub Actions)

To deploy the API directly from a local machine without going through GitHub:

```bash
# Publish
dotnet publish src/Summerdawn.Evelyn.Api/Summerdawn.Evelyn.Api.csproj \
  --configuration Release \
  --output .publish/api

# Zip
Compress-Archive -Path .publish/api/* -DestinationPath .publish/api.zip -Force

# Deploy
az webapp deploy \
  --resource-group rg-summerdawn-evelyn \
  --name app-summerdawn-evelyn-api \
  --src-path .publish/api.zip \
  --type zip \
  --restart true \
  --track-status true
```

---

## Verifying the Deployment

```bash
# Check API health
curl https://app-summerdawn-evelyn-api.azurewebsites.net/check

# Ask the assistant agent
curl -X POST https://app-summerdawn-evelyn-api.azurewebsites.net/api/assistant \
  -H "Content-Type: application/json" \
  -d '{"question": "How many contacts are in the database?"}'

# If ApiKey is set, include the header
curl -X POST https://app-summerdawn-evelyn-api.azurewebsites.net/api/assistant \
  -H "Content-Type: application/json" \
  -H "X-Api-Key: <your-api-key>" \
  -d '{"question": "How many contacts are in the database?"}'
```

Dashboard URL: `https://<auto-generated>.azurestaticapps.net`

---

## Troubleshooting

**Database not accessible after API restart**

The SQLite file lives on an Azure Files SMB mount at `/home/evelyn-data`. After a cold start or restart, the mount can take a few seconds to become available. If a request to the assistant agent immediately after restart returns a database-not-found or file-access error, wait a few seconds and retry. If the problem persists, confirm that `Evelyn__DataDirectory` is set to `/home/evelyn-data` and that the storage mount is listed under **App Service → Configuration → Path mappings → Storage mounts**.

**GitHub Actions deployment fails even though the publish step succeeds**

`dotnet publish` respects the `<IsPublishable>` MSBuild property. `Directory.Build.props` sets it to `false` globally so that libraries and test projects are never accidentally published. If a deployable project (Dashboard, API) is missing `<IsPublishable>true</IsPublishable>` in its `.csproj`, `dotnet publish` will exit 0, produce no output, and leave the publish directory empty — causing the deploy step to fail with a path-not-found error. The fix is to add `<IsPublishable>true</IsPublishable>` to the project's `<PropertyGroup>`.
