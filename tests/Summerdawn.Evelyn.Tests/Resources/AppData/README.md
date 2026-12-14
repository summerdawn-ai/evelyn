# Manual Test Data

This directory contains a minimal synthetic Evelyn database set for manual exploratory validation. All contacts, interactions, grants, peers, and credentials in these files are fictional.

The checked-in database set contains:

- `raw.db` with synthetic raw LinkedIn and Microsoft data awaiting conversion;
- `derived.db` with synthetic contacts and interactions;
- `app.db` with federation grants and peers.

The scripts in `Scripts` contain the synthetic rows used to populate the databases.

## Configuration

[appsettings.demo.json](appsettings.demo.json) defines the synthetic owner and uses `ClientSecretCredential`. The existing [appsettings.json](appsettings.json) remains available for manual configuration. Keep credentials out of both files.

Set these variables in the environment that runs Evelyn. Use a demo service principal with access to the Foundry project and its model deployment.

| Environment Variable | Value |
| --- | --- |
| `Evelyn__Agents__Providers__Default__Type` | `FoundryProject` |
| `Evelyn__Agents__Providers__Default__BaseUrl` | Project endpoint, e.g. `https://<resource>.services.ai.azure.com/api/projects/<project>` |
| `Evelyn__Agents__Providers__Default__Credential__TenantId` | Microsoft Entra tenant ID |
| `Evelyn__Agents__Providers__Default__Credential__ClientId` | Application (client) ID |
| `Evelyn__Agents__Providers__Default__Credential__ClientSecret` | Client secret value supplied through a secret manager |

If your deployment name differs from the [server defaults](../../../../src/Summerdawn.Evelyn.Server/appsettings.Default.json), set `Evelyn__Agents__Types__Interactive__Model` for assistant queries and `Evelyn__Agents__Types__Pipeline__Model` for pipeline work.

## Usage

From the repository root in Bash with the .NET 10 SDK, build the server and copy the three databases and settings into a private temporary directory. Use a fresh copy for each run so SQLite writes stay outside the checkout.

```bash
dotnet build src/Summerdawn.Evelyn.Server -c Release
fixture=tests/Summerdawn.Evelyn.Tests/Resources/AppData
data=$(mktemp -d) || exit 1
cp "$fixture"/{app,derived,raw}.db "$data/" &&
cp "$fixture/appsettings.demo.json" "$data/appsettings.json" || exit 1
export Evelyn__DataDirectory="$data"
cli=src/Summerdawn.Evelyn.Server/bin/Release/net10.0/evelyn.dll
```

Run a live query in the same shell. This sends the question and relevant synthetic data to the configured model. Compare the answer with [the seeded contacts](Scripts/seed-derived.sql).

```bash
dotnet "$cli" ask "Using my local contacts only, name one contact and their company. Answer in one sentence." --settings "$data/appsettings.json"
```

To start the API and dashboard on localhost using the same copy, run the following command.

```bash
dotnet "$cli" serve --port 5002 --settings "$data/appsettings.json"
```

Check that `GET /check` returns HTTP 200 and `GET /api/federation/peers` returns two peers. Supply the `X-Api-Key` header if API key authentication is enabled. These checks exercise the local server without calling Foundry.

### Validate the Dashboard and Remote CLI

Open the combined server at `http://localhost:5002/` in a local browser. Blazor uses the same origin automatically. In **Settings**, verify two grants and two peers. With live Foundry access, return to chat and ask “Who does Alice Example work for? Use local contacts only.” Expect **Northstar Robotics**.

To test the same question over A2A, leave the server running and use another Bash shell at the repository root with .NET 10 on its path. For the default anonymous demo, leave remote authentication variables unset.

If the server uses `Authentication__Mode=ApiKey`, enter its `Authentication__ApiKey` in the dashboard when prompted. Before running the remote command, set `Evelyn__Remote__Authentication__Mode=ApiKey` and supply the same server key through `Evelyn__Remote__Authentication__ApiKey` in the client shell. Keep the Foundry client secret on the server.

```bash
export Evelyn__Remote__Endpoint=http://localhost:5002/api/a2a
dotnet src/Summerdawn.Evelyn.Server/bin/Release/net10.0/evelyn.dll ask "Who does Alice Example work for? Use local contacts only." --remote
```

Expect the same employer in the remote answer. Both chat and remote queries call the configured model.
