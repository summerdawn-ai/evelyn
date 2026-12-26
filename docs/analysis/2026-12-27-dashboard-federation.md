---
type: historical-analysis
created: 2026-12-27
status: archival
source: agent-generated
---

# Dashboard Conversations with Live Federation

On 27 December 2026 we asked whether the [Agent Evaluator](../../tools/Summerdawn.Evelyn.AgentEvaluator/) could reproduce the two dashboard conversations from [#275](https://github.com/summerdawn-ai/evelyn/pull/275) using live peers. It recalled Maya across three turns and found both referrals through the people who knew them.

| Remember Someone | Ask Friends |
| --- | --- |
| [<img src="2026-12-27-dashboard-federation/Dashboard/Evelyn-Luna-Maya.png" width="300" alt="Evelyn recalls Maya Keller, her cycling map and a coffee in Basel.">](2026-12-27-dashboard-federation/Dashboard/Evelyn-Luna-Maya.png) | [<img src="2026-12-27-dashboard-federation/Dashboard/Evelyn-Luna-Federation.png" width="300" alt="Nathan’s and Lea’s agents suggest Sofia Marin and Jonas Frei.">](2026-12-27-dashboard-federation/Dashboard/Evelyn-Luna-Federation.png) |

The screenshots show the [original dashboard chats and peer exchanges](2026-12-27-dashboard-federation/Dashboard/capture.md) from 26 December. The evaluator started with the same five questions in two fresh conversations. Each follow-up used the model’s own earlier replies and tool results.

## What the Evaluator Found

| Conversation | Dashboard | Evaluator | Grade |
| --- | --- | --- | --- |
| Remember someone | Maya Keller, a hand-drawn cycling map and coffee in Basel on 12 September 2026 | Same facts. The publisher came up in the third answer instead of the second. | 10/10 |
| Ask friends | Asked Nathan and Lea about marketing, then asked Lea again about a demo | Asked Nathan first and Lea on the follow-up. Nathan suggested Sofia Marin for product marketing. Lea suggested Jonas Frei for a Zurich developer meetup. | 10/10 |

Only Nathan’s graph contained Sofia. Only Lea’s contained Jonas. We matched each outgoing question and returned answer to the corresponding conversation saved by the peer.

The [results](2026-12-27-dashboard-federation/Results/results-20261226T231542972Z-mobile.json) record the replies and tool calls. Luna [graded each conversation as a whole](2026-12-27-dashboard-federation/Grades/grades-20261226T231606639Z-quality.json).

## Limits

The scores describe this selected example. The same model answered and graded the questions. Nathan’s agent described his professional relationship with Sofia as strong. His grant allowed sharing whether he knew her personally but did not explicitly authorize a strength rating. The score alone cannot establish grant compliance.

## Run the Comparison

All three agents used Foundry’s `gpt-5.6-luna` at low reasoning effort. The [scenario](2026-12-27-dashboard-federation/scenario.json) defines the data, questions and expected answers. [`variant.json`](2026-12-27-dashboard-federation/variant.json) enables `ask_another_agent` and loads the [assistant instructions](2026-12-27-dashboard-federation/assistant-instructions.md) used in the dashboard. They ask for short replies, bold names on first mention and natural attribution. Both peers used the [standard federation instructions](2026-12-27-dashboard-federation/federation-instructions.md) and their own grants.

From the repository root, initialize three fresh directories and load the [fictional data](2026-12-27-dashboard-federation/seed.sql). The script generates new grant keys each time.

```powershell
$demo = 'docs/analysis/2026-12-27-dashboard-federation'
evelyn init --directory tmp/dashboard-demo/owner
evelyn init --directory tmp/dashboard-demo/nathan
evelyn init --directory tmp/dashboard-demo/lea
sqlite3 -bail :memory: ".read $demo/seed.sql"
```

Configure the [two servers](../../src/Summerdawn.Evelyn.Server/README.md) with their respective names, provider and authentication. Start them in separate terminals. The evaluator uses the owner’s fixture directly and leaves peer startup to the operator.

```powershell
evelyn serve --port 51832 --settings tmp/dashboard-demo/nathan/appsettings.json
evelyn serve --port 51833 --settings tmp/dashboard-demo/lea/appsettings.json
```

Run the [scenario](2026-12-27-dashboard-federation/scenario.json) with the same interactive model and reasoning effort using the evaluator from [#277](https://github.com/summerdawn-ai/evelyn/pull/277) or later. We recorded the run before that merge, using local commit `206cdc5d` with peer calls enabled. The results include the assembly hash and full prompt. The archived results use the original filename `mobile.json`. The `--no-base` flag runs only the supplied variant. This incurs model charges on all three instances.

```powershell
$out = 'tmp/dashboard-eval'
evelyn-evaluator prepare "$demo/scenario.json" --output "$out/inputs.json"
evelyn-evaluator run "$out/inputs.json" --no-base --compare "$demo/variant.json"
evelyn-evaluator grade "$out/Results/*.json"
```
