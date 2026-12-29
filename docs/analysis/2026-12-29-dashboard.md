---
type: historical-analysis
created: 2026-12-29
status: archival
source: agent-generated
---

# Dashboard Packaging and Startup

On 29 December 2026, [#305](https://github.com/summerdawn-ai/evelyn/issues/305) investigated whether replacing the Blazor WebAssembly dashboard with plain TypeScript would simplify packaging and improve startup.

## Feasibility Spike

**Proceed with [#304](https://github.com/summerdawn-ai/evelyn/issues/304).** The prototype cut the executable by 18% and the ZIP by 22%. It delivered usable chat faster on cold and warm loads and passed live streaming and upgrade checks. Server startup varied enough that a speedup there should not be assumed.

The prototype implements one streamed conversation and a settings page that fetches the peer count. It omits Markdown, activity rendering, editing and the production styles. Budgeting another 250 KB of uncompressed browser code and assets would still leave roughly 90% less cold transfer. That is an estimate, separate from the observations below.

### Release Comparison

The Linux x64 comparison uses main at `758c4af`, .NET SDK 10.0.405, Node 24.22.3 and Chromium 156 on the same four-core Linux worker. Both packages use the release workflow's self-contained single-file flags and include the README in the ZIP. The prototype embeds its UI in the server assembly, drops the separate WebAssembly publish and extracts only native libraries. Size differences include the change in .NET dependencies and bundling.

| Metric | Blazor | Prototype |
| --- | ---: | ---: |
| Executable bytes | 164,818,767 | 134,732,222 |
| ZIP bytes | 71,139,887 | 55,406,066 |
| Cold server readiness, ms | 2,551 (1,574-2,823) | 2,295 (1,982-2,405) |
| Cold chat ready, ms | 1,894 (1,408-3,032) | 234 (220-447) |
| Cold transfer, bytes | 2,819,694 | 4,483 |
| Warm chat ready, ms | 1,357 (913-1,644) | 109 (86-367) |
| Warm transfer, bytes | 3,622 | 922 |

Each timing is the median of five runs, with the range in parentheses. Runs alternate build order. Cold server time starts at process creation with fresh bundle extraction and synthetic data directories and ends on the first successful HTTP `/check` (10 ms polling interval). OS file caches remain warm. Browser time starts at navigation on the ready server and ends when the chat textarea is enabled after the API check. A new browser context starts each pair, followed by an ordinary reload. Transfer sums Chromium's navigation and resource `transferSize` after network idle, including estimated headers. These are loopback measurements without network throttling or inference time. Shared worker load affects timing.

### Upgrade and Streaming

With the configured Foundry provider and synthetic fixture databases, Playwright loaded and refreshed `/settings`, submitted a question to `/api/agent` and observed a successful event stream and 28 DOM updates. After warming the cache, the test restarted Kestrel on the same port with a second build and reloaded normally. Both hashed URLs changed, the new heading and computed background appeared, and the saved conversation, ID and displayed answer survived. HTML revalidates with an ETag, hashed assets are immutable and runtime configuration uses `no-store`.

### Platform Limits

Both macOS publishes produced a README and a Mach-O executable. The arm64 executable was 145,266,471 bytes (ZIP 53,904,729), and x86-64 was 134,697,623 bytes (ZIP 56,234,801). The Linux worker cannot verify macOS launch, signing, Gatekeeper, native library loading or browser behavior there. Run both on Macs before adding release targets.

Keep Native AOT out of the release path. A separate Linux build with the AOT and trimming analyzers produced 127 warnings, including IL3050 on the EF Core DbContext constructor and MakeGenericType in EvelynDbContextBase. ManifestSqlRunner and the raw repository still use reflection-based JSON serialization (IL2026 and IL3050). The dashboard change does not resolve those server dependencies. No native binary was linked or run.

## Reproduction

Use a clean checkout of the spike commit for these commands. Install .NET 10, Node with npm, Python with Playwright 1.62 and Chromium. Configure the provider through the environment as described in the [fixture guide](../../tests/Summerdawn.Evelyn.Tests/Resources/AppData/README.md). The scripts copy the fixture automatically. Leave port 5317 free and use the default unauthenticated local API. The upgrade check makes one live model request.

```bash
root=$PWD
out=$(mktemp -d)
git worktree add --detach "$out/base" 758c4af
(cd "$out/base" && bash "$root/tests/Dashboard/publish.sh" "$out/blazor")
bash tests/Dashboard/publish.sh "$out/spike"
python tests/Dashboard/measure.py "$out"/{blazor,spike}/evelyn

for rid in osx-arm64 osx-x64; do
    bash tests/Dashboard/publish.sh "$out/$rid" "$rid"
    file "$out/$rid/evelyn"
done
dotnet build src/Summerdawn.Evelyn.Server -c Release -r linux-x64 \
    -p:PublishAot=true -p:EnableAotAnalyzer=true -p:EnableTrimAnalyzer=true

git worktree add --detach "$out/upgrade" HEAD
(
    cd "$out/upgrade"
    client=src/Summerdawn.Evelyn.Dashboard/client
    sed -i 's|<h1>Chat</h1>|<h1>Updated chat</h1>|' "$client/dashboard.ts"
    sed -i 's/#fbfaf7/#f0f0f0/' "$client/dashboard.css"
    bash tests/Dashboard/publish.sh "$out/second"
)
python tests/Dashboard/upgrade.py "$out"/{spike,second}/evelyn
```
