# Evelyn Agent Evaluator

Agent evaluator to compare models, instructions, tools or input messages on the same fictional cases.

The `prepare` command works offline. **The `run` and `grade` commands contact model providers and may incur charges.**

## Getting Started

From the repository root in PowerShell, build the CLI and prepare one assistant question. This requires the .NET 10 SDK. The example keeps generated files under the ignored `tmp` directory.

```powershell
$tool = 'tools/Summerdawn.Evelyn.AgentEvaluator'
dotnet build $tool
$env:PATH = (Resolve-Path "$tool/bin/Debug/net10.0").Path + [IO.Path]::PathSeparator + $env:PATH
$cases = "$tool/Resources/Scenarios"
$variants = "$tool/Resources/Variants"
$experiment = 'tmp/agent-evaluator/last-event'

evelyn-evaluator prepare "$cases/assistant-focused.json" --case assistant-a05-001 --output "$experiment/inputs.json"
```

Open the prepared file. The user asks for the latest AI event as of 7 October 2026. The reference answer is the London AI lunch on 4 October. A later meetup is still in the future. Only the judge sees the reference answer.

With a configured provider, execute the prepared file and grade the answer.

```powershell
evelyn-evaluator run "$experiment/inputs.json"
evelyn-evaluator grade "$experiment/Results/*.json"
```

Use a fresh experiment directory for each question set. Output files are never overwritten.

## Structure

`Commands/Handlers` implements `prepare`, `run` and `grade`. `Models` defines the input and result formats. `Execution` builds prompts, binds tools and records model calls. `Helpers` handles file I/O and response validation.

| Input | Purpose |
| --- | --- |
| [Databases](Resources/Databases/README.md) | Synthetic SQLite databases, seed scripts and optional local profile snapshots |
| [Scenarios](Resources/Scenarios) | One agent, one database reference and a set of cases with expectations |
| [Variants](Resources/Variants) | Small, independent changes to a prepared file |
| [Quality](Resources/Rubrics/quality.md) and [retrieval](Resources/Rubrics/retrieval.md) | Markdown criteria for evaluating saved answers |

```text
last-event/
  inputs.json
  Results/
    results-20261218T091530123Z-base.json
    results-20261218T091530123Z-candidate.json
  Grades/
    grades-20261218T092000456Z-quality.json
```

## Configuration

The CLI loads the Server's embedded defaults and local Evelyn settings. Like the Server, `--settings a.json b.json` loads those files in order instead of AppData. Use `--no-default-settings` to omit embedded defaults. Supply custom settings on each command that needs them. Credentials stay in the provider configuration.

`prepare` resolves the agent type's provider, deployment and reasoning effort. If the default provider is named `Default` but only one differently named provider exists, the CLI prints and uses that provider. Set `--provider` or `--model` to override the selection. `run` uses the saved selection and looks up its connection by provider name. `grade` defaults to the interactive provider and deployment and accepts its own `--provider` and `--model`.

Use trusted fictional data only. Each experiment works on temporary copies of the selected databases. The agent can use its read-only database lookup and a local profile function for cases with profile IDs. Installed databases, MCP servers, write tools and remote federation calls are excluded. Provider-hosted `web_search` can send queries externally. Preparation includes it when the agent, role and provider enable it. An explicit variant can opt in for a supported agent on a Responses or Foundry provider configured with that tool.

`grade` reads `Resources/Rubrics/quality.md` beside the executable. The build copies the default rubric there. Pass `--rubric` to try an edited file directly.

## Usage

### Compare Models

Check that the [deployment names](Resources/Variants) exist on your provider. The following runs only the two alternatives and repeats each twice.

```powershell
$experiment = 'tmp/agent-evaluator/privacy'
evelyn-evaluator prepare "$cases/privacy-filter.json" --output "$experiment/inputs.json"
evelyn-evaluator run "$experiment/inputs.json" --no-base --repeat 2 --compare `
    "$variants/gpt-5.6-luna.json" "$variants/gpt-6-luna.json"
evelyn-evaluator grade "$experiment/Results/*.json"
```

### Compare Reasoning Effort

To keep the deployment, tools and messages fixed, save this as `high.jsonc` and pass it to `run` with `--compare high.jsonc`. Use a model and provider that support the requested level.

```jsonc
{
  // Inherit the model from inputs.json.
  "configuration": { "reasoningEffort": "High" }
}
```

### Compare System Messages

The Network assistant scenarios omit common tags. Compare two questions with and without the [sample vocabulary](Resources/Variants/network-tags.md), then regrade the same evidence for retrieval quality.

```powershell
$experiment = 'tmp/agent-evaluator/tags'
evelyn-evaluator prepare "$cases/contact-questions.json" --case assistant-a01-001 assistant-a03-001 --output "$experiment/inputs.json"
evelyn-evaluator run "$experiment/inputs.json" --compare "$variants/network-tags.json"
evelyn-evaluator grade "$experiment/Results/*.json"
evelyn-evaluator grade "$experiment/Results/*.json" --rubric "$tool/Resources/Rubrics/retrieval.md"
```

### Compare Instructions, Tools or Messages

Each `--compare` file applies independently to the baseline. A patch can change `configuration` and the messages of existing cases. For example, place this patch beside the two candidate Markdown files.

```json
{
  "configuration": {
    "instructionsFile": "assistant.md",
    "tools": {
      "query_database": { "descriptionFile": "query.md" },
      "web_search": null
    }
  }
}
```

Change one property at a time to isolate its effect. Omitted properties are inherited, objects merge by key, `null` removes a key and arrays replace the entire array. Choose either inline `instructions`, `description` or `content`, or the corresponding property ending in `File`. Paths are relative to the file declaring them. The provider owns the web search description and schema. Use `"web_search": {}` to add it.

To prototype a shorter email prompt, prepare [conversation enrichment](Resources/Scenarios/conversation-enrichment.json) and use a patch like this with a local text file containing the proposed user message.

```json
{
  "cases": {
    "conversation-enrichment-001": {
      "messages": [{ "role": "user", "contentFile": "shorter.txt" }]
    }
  }
}
```

Named `configuration.systemMessages` precede case messages in declaration order. Replacing an entry preserves its position. New entries append. The last case message must have role `user`.

### Compare Different Checkouts

Prepare each implementation separately. A complete prepared file containing `agent` replaces the baseline in full, including the tool list. To compare prompt builders with the same tool implementation, use `evelyn-evaluator run original.json --compare shortened.json`. To test different tool implementations, execute each run from the corresponding build. Pass both result paths to `grade`, baseline first.

`run` checks fixture hashes before contacting a model. Prepare again after changing a database or profile snapshot. Comparing distinct prepared fixtures prints a warning. Comparisons require the same agent, case IDs and expectations. Each prepared file locates its database relative to its own directory.

## Reading the Evidence

- **Inputs** default to `inputs.json`. They contain database hashes, resolved configuration and user messages. `preparation` records the UTC time, scenario, evaluator assembly hash and available Git metadata. An ineligible case has no messages. Review the input before paying for a run.
- **Results** contain one execution per file. `execution` records the build, Git revision, input references and elapsed time. `request` captures the resolved configuration, schemas and cases. `answers` records available tool names, tool arguments and results, visible intermediate messages, final text, parsed structured output, token totals, retries and timings. Reasoning traces are excluded. Provider-hosted search evidence is limited to what the provider returns.
- **Grades** compare each file with the first one supplied. Globs expand in filename order. The judge receives the rubric, expectations, messages and visible evidence without candidate labels or model names. Averages use only cases graded successfully across every file. `changedAnswers` compares literal final text. Review the reasons before treating a score change as a quality improvement.

Count individual calls separately from `toolRounds`. Multiple SQL calls can occur in one round. `modelMs` includes network time and retry waits. `databaseMs` measures local query function time. Missing token counts mean the provider did not report usage. Keep results local until reviewed for prompts, tool results and other sensitive data.

`answered` means no exact check was requested. `passed` and `mismatch` refer to exact fields only. A mismatch, `agent-error` or `invalid-output` makes a run exit unsuccessfully. Grading distinguishes `missing-answer`, `judge-error` and `invalid-grade` from a valid zero. Interrupted runs preserve completed cases. Use `--output-directory` for run results or `--output` for a prepared file or grade file.

## Adding a Scenario

Scenarios and variants accept comments and trailing commas. Use `.jsonc` for commented files so editors can validate them. Generated files are strict JSON.

Start with a [contact enrichment case](Resources/Scenarios/contact-enrichment.json). Use `question` for assistant and federation, `interactionId` for filters and interaction enrichment, `identityId` for deduplication and `contactId` for other contact agents. The agent selects the production prompt builder. A federation scenario also supplies a fictional `grant`.

```json
{
  "agent": "contact-enrichment",
  "database": "../Databases/Pipeline",
  "cases": [
    {
      "id": "current-role",
      "input": { "contactId": "b8eaa2d6-2601-56e8-abee-ec673f200068" },
      "expectedOutput": { "contact": { "primaryCompany": "Common Thread Studio" } },
      "expectedResponse": { "summary": "Research Lead at Common Thread Studio." },
      "expectedBehavior": "Use the Microsoft contact to update the old role."
    }
  ]
}
```

`expectedOutput` checks only the specified fields, including JSON types and array order. A missing field differs from explicit null. `expectedResponse` supplies a reference answer or partial object for semantic grading. Each case needs at least one mode and a field cannot use both. Use `expectedBehavior` for optional evidence or process criteria. Database writes, conversion, pipeline scheduling and retries of pending work require integration tests.
