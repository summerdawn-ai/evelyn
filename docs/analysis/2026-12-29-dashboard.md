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

Use a clean checkout of the spike commit `745a203` for these commands. Install .NET 10, Node with npm, Python with Playwright 1.62 and Chromium. Configure the provider through the environment as described in the [fixture guide](../../tests/Summerdawn.Evelyn.Tests/Resources/AppData/README.md). The scripts copy the fixture automatically. Leave port 5317 free and use the default unauthenticated local API. The upgrade check makes one live model request.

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

## Full Migration (#304)

The first full port (`ce83fda`) used Node.js for the measurements below. The full client kept the server API and CLI. It uses native links and browser history, the existing styles and icons, and the v1 local and session storage keys. On Linux x64 the single-file executable measured 134,891,966 bytes and the release ZIP measured 55,462,748 bytes. The published directory contained only the executable and README.

Five additional runs on the same machine used the same methodology as the spike. Compared with the Blazor sample above, cold transfer fell by 94%. Server startup ranges overlap.

| Metric | Blazor | Full TypeScript |
| --- | ---: | ---: |
| Cold server readiness, ms | 2,551 (1,574-2,823) | 2,397 (2,342-2,854) |
| Cold chat ready, ms | 1,894 (1,408-3,032) | 350 (226-714) |
| Cold transfer, bytes | 2,819,694 | 164,393 |
| Warm chat ready, ms | 1,357 (913-1,644) | 170 (112-379) |
| Warm transfer, bytes | 3,622 | 922 |

### Clean Single-File Builds

A clean source tree produced the following packages. Each contained just the executable and README. ZIP sizes can vary slightly between builds. The Linux x64 executable ran locally. The other five targets were cross-published and checked with `file` only.

| RID | Executable bytes | ZIP bytes |
| --- | ---: | ---: |
| linux-x64 | 134,891,966 | 55,462,757 |
| linux-arm64 | 145,635,688 | 53,292,637 |
| win-x64 | 138,590,403 | 56,258,331 |
| win-arm64 | 150,714,583 | 54,395,965 |
| osx-arm64 | 145,427,463 | 53,956,774 |
| osx-x64 | 134,858,615 | 56,276,780 |

### Browser Checks

The same [Playwright scenarios](../../tests/Dashboard/parity.py) passed on both published dashboards. All 14 screenshot pairs matched pixel for pixel in Chromium at 1440 x 900 and 390 x 844. The seven views were empty chat, populated chat with expanded reasoning, settings, both federation lists and both edit forms. The harness normalizes the random greeting, uses identical mocked API responses, and disables animation when taking screenshots.

The scenarios cover the key prompt, Enter and modified Enter, Markdown, reasoning, database and peer activity, federation tool results, stop, failed and incomplete runs, conversation reset, refresh, history, peer validation override and grant and peer administration. A separate [live check](../../tests/Dashboard/upgrade.py) on synthetic data started a real chat in Blazor, changed executables without clearing the browser cache, restored the prior answer and continued with the same thread ID. It also checked a grants deep link, reload, cache headers and separate dashboard/API ports. In a separate manual Playwright run against the real API and a temporary copy of the fixtures, the dashboard created a grant, validated a loopback peer using that grant, and edited and deleted both records.

These checks cover Chromium desktop and a narrow viewport. Coverage excludes physical mobile devices, Safari and Firefox. The Markdown examples cover common formatting only. Marked and DOMPurify render sanitized Markdown, so raw HTML and uncommon extensions may differ.

### Build without Node.js

The follow-up separates layout into native HTML templates and moves the build into [Dashboard.targets](../../src/Summerdawn.Evelyn.Dashboard/Dashboard.targets). Microsoft.TypeScript.MSBuild 7.0.1 supplies the native Go implementation of the TypeScript compiler. ESBuild.AspNetCore 0.28.2.1 supplies esbuild 0.28.2. Both tools run on the build machine and stay out of the publish directory. Type checking is a separate step because esbuild strips types without checking them.

NuGet restores both tools. The trade-off is a second download source for the browser libraries. MSBuild retrieves individual files from jsDelivr's npm mirror, pins their SHA-256 hashes and reuses the local cache. No package install scripts run. A fresh Linux x64 publish with Node.js and npm off `PATH` produced a 134,894,526-byte executable and a 55,461,798-byte ZIP. A cached build succeeded offline and a deliberate type mismatch stopped the Server build with TS2322. An intentionally incorrect SHA-256 pin in a scratch copy stopped the download step with MSB3952.

All 14 screenshot pairs still matched. In five Chromium runs the HTML template version transferred 166,842 bytes cold and 922 bytes on reload. These checks overlapped with cross-publishing, so the earlier isolated timing comparison remains the reference.

### Repeat the Comparison

For the current checkout, use .NET 10, Python with Playwright 1.62, Chromium and Pillow. Follow the provider setup above for live checks. To reproduce the original full-port measurements, use `ce83fda` with Node.js 24 and npm. Leave ports 5317 and 5318 free. The live upgrade makes two model requests.

```bash
root=$PWD
out=$(mktemp -d)
git worktree add --detach "$out/base" 758c4af
(cd "$out/base" && bash "$root/tests/Dashboard/publish.sh" "$out/blazor")
bash tests/Dashboard/publish.sh "$out/port"
for rid in linux-arm64 win-x64 win-arm64 osx-arm64 osx-x64; do
    bash tests/Dashboard/publish.sh "$out/$rid" "$rid"
done
python tests/Dashboard/measure.py "$out"/{blazor,port}/evelyn
python tests/Dashboard/parity.py "$out"/{blazor,port}/evelyn "$out/screens"
python tests/Dashboard/upgrade.py "$out"/{blazor,port}/evelyn
```
