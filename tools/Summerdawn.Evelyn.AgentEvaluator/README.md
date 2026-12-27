# Evelyn Agent Evaluator

Agent evaluator to compare models, instructions, tools or input messages on the same fictional cases.

The `prepare` command works offline. **The `run` and `grade` commands contact model providers and may incur charges.**

## Project Structure

Start in [Commands/Handlers](Commands/Handlers) to follow a command or [Resources](Resources) to set up an experiment.

```text
Summerdawn.Evelyn.AgentEvaluator/
├── Commands/            # CLI commands and options
│   └── Handlers/        # prepare, run and grade
├── Execution/           # prompt builders, model calls and tool execution
├── Helpers/             # file handling and response validation
├── Models/              # scenarios, prepared inputs, variants and results
├── Properties/          # launch profiles
├── Resources/
│   ├── Databases/       # synthetic SQLite databases and seed scripts
│   ├── Rubrics/         # grading criteria
│   ├── Scenarios/       # test cases grouped by agent and database
│   └── Variants/        # example changes to a baseline
└── Program.cs           # application entry point
```

Use the [database guide](Resources/Databases/README.md) to choose a dataset or rebuild it from SQL. Browse the [scenarios](Resources/Scenarios), [variants](Resources/Variants) and [rubrics](Resources/Rubrics) for examples.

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

## Usage

Use `evelyn-evaluator prepare` to build the inputs, `run` to compare variants and `grade` to score the answers and print both comparison tables. All three commands accept `--settings` and `--no-default-settings`. See [Configuration](#configuration) for the loading order.

The PowerShell examples run from the repository root with `evelyn-evaluator` on your path. If you skipped [Getting Started](#getting-started), set these paths once.

```powershell
$tool = 'tools/Summerdawn.Evelyn.AgentEvaluator'
$cases = "$tool/Resources/Scenarios"
$variants = "$tool/Resources/Variants"
```

### Data and Tool Access

Use trusted fictional data only. Each experiment works on temporary copies of the selected databases. The agent can use its read-only database lookup and a local profile function for cases with profile IDs. Installed databases, MCP servers and write tools are excluded.

Peer calls are off by default. To let the assistant send real questions to peers, start the test instances listed in the fixture's `FederationPeer` table and add `"ask_another_agent": {}` under `configuration.tools` in a [variant](#variants). Check the endpoints and grants first. Peers may store conversations and incur model charges.

Provider-hosted `web_search` can send queries externally. Preparation includes it when the agent, role and provider enable it. An explicit variant can opt in for a supported agent on a Responses or Foundry provider configured with that tool.

### Selecting Providers and Models

`prepare` resolves the agent type's provider, deployment and reasoning effort. If the default provider is named `Default` but only one differently named provider exists, the CLI prints and uses that provider. Set `--provider` or `--model` to override the selection.

`run` uses the saved selection and looks up its connection by provider name. `grade` defaults to the assistant provider and deployment and accepts its own `--provider` and `--model`.

### Comparing Models

Check that the [deployment names](Resources/Variants) exist on your provider. The following runs only the two alternatives and repeats each twice.

```powershell
$experiment = 'tmp/agent-evaluator/privacy'
evelyn-evaluator prepare "$cases/privacy-filter.json" --output "$experiment/inputs.json"
evelyn-evaluator run "$experiment/inputs.json" --no-base --repeat 2 --compare `
    "$variants/gpt-5.6-luna.json" "$variants/gpt-6-luna.json"
evelyn-evaluator grade "$experiment/Results/*.json"
```

### Comparing Reasoning Effort

To keep the deployment, tools and messages fixed, save this as `high.jsonc` and pass it to `run` with `--compare high.jsonc`. Use a model and provider that support the requested level.

```jsonc
{
  // Inherit the model from inputs.json.
  "configuration": { "reasoningEffort": "High" }
}
```

### Comparing System Messages

The Network assistant scenarios omit common tags. Compare two questions with and without the [sample vocabulary](Resources/Variants/network-tags.md).

```powershell
$experiment = 'tmp/agent-evaluator/tags'
evelyn-evaluator prepare "$cases/contact-questions.json" --case assistant-a01-001 assistant-a03-001 --output "$experiment/inputs.json"
evelyn-evaluator run "$experiment/inputs.json" --compare "$variants/network-tags.json"
evelyn-evaluator grade "$experiment/Results/*.json"
```

The sample contains 16 entries and hints at both AI and DJ bookings. To check whether the assistant treats the list as exhaustive, add a question about a rare topic present in the database but absent from the sample.

### Comparing Instructions, Tools or Messages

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

To isolate one change, keep just that property in the [variant](#variants). The provider owns the web search description and schema. Use `"web_search": {}` to enable it.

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

### Comparing Different Checkouts

Prepare each implementation separately. To compare prompt builders with the same tool implementation, use `evelyn-evaluator run original.json --compare shortened.json`. To test different tool implementations, execute each run from the corresponding build. Pass both result paths to `grade`, baseline first.

`run` checks fixture hashes before contacting a model. Prepare again after changing a database or profile snapshot. Comparing distinct prepared fixtures prints a warning.

### Grading Answers

`grade` uses the [answer quality rubric](Resources/Rubrics/quality.md) copied beside the executable at build time. Use `--rubric` to grade the same answers against different criteria without rerunning the agent. For example, regrade the [system message comparison](#comparing-system-messages) for retrieval quality:

```powershell
$experiment = 'tmp/agent-evaluator/tags'
evelyn-evaluator grade "$experiment/Results/*.json" --rubric "$tool/Resources/Rubrics/retrieval.md"
```

### Comparing Scores and Performance

`run` prints calls, tool rounds and elapsed time for each case. Several calls can happen in one round. After grading, the first table pairs the answers by case. The second averages each result file over the cases graded successfully in every run.

```text
Case               Variant       Score  Calls  Rounds   Tokens  ModelMs    DbMs  Retries
assistant-a01-001  base             10      1       1     6280     4640     564        0
                   network-tags     10      3       3    14737     6195       3        0
assistant-a03-001  base              8      2       2    13762     6509      74        0
                   network-tags      8      3       2    11408     6409       2        0

Averages over 2 cases graded in every run
Variant       Score  Calls  Rounds   Tokens  ModelMs    DbMs  Retries
base            9.0    1.5     1.5  10021.0   5574.5   319.0      0.0
network-tags    9.0    3.0     2.5  13072.5   6302.0     2.5      0.0
```

In this run, the tags doubled the average number of calls without changing the score. `ModelMs` includes network and retry time. `DbMs` measures local database calls. A dash means the score or token count was unavailable. Repeated variant names include the input file's position in brackets.

### Adding a Scenario

Start with a [scenario](Resources/Scenarios) for the same agent. To try the [example below](#scenarios), save it as `Resources/Scenarios/current-role.json` and prepare it offline.

```powershell
evelyn-evaluator prepare "$cases/current-role.json" --output tmp/agent-evaluator/current-role/inputs.json
```

Check the generated user message for the evidence you expect the agent to see. The evaluator builds the prompt without writing the answer back to the database. Use integration tests for persistence, conversion, scheduling and retries.

## File Formats

Follow the `current-role` case from a contact ID to a graded answer. The scenario and variant are complete examples. The generated files are shortened for readability, and the answer and score are illustrative.

### Scenarios

The scenario tells the evaluator which agent to test, where to find the database and what to expect. Here we want to know whether contact enrichment picks up Mira's new job.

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

`run` checks the company in `expectedOutput` exactly. `grade` accepts paraphrases of `expectedResponse` and uses `expectedBehavior` as guidance. You can use either kind of expectation or both on different fields. The agent sees none of them.

The database folder is relative to the scenario file. For refinement, `owner` can supply `names`, `emailAddresses` and `profileUrls`.

Each case needs a unique ID. Each input must match the agent and can also list local profile IDs in `input.profiles` for [profile lookup](Resources/Scenarios/contact-enrichment-profiles.json).

| Agent | Required fields |
| --- | --- |
| Assistant | `input.question` or `input.messages` |
| Federation | `input.question` or `input.messages`, plus a fictional `grant` at the scenario level |
| Privacy and importance filters, conversation and event enrichment | `input.interactionId` |
| Contact deduplication | `input.identityId` |
| Contact attribution, enrichment and rollup | `input.contactId` |

#### Conversational Agents

Assistant and federation cases support three formats. The examples below use the [Network database](Resources/Databases/Network/).

- **Single question** — Use `input.question` for a standalone request. If the scenario defines `context`, `prepare` puts it before the question in the same user message. Use this to set a shared reference date for synthetic data.
- **Single question with fixed history** — Use `input.messages` to supply the earlier conversation and the final question. `prepare` preserves the roles and message order and skips the scenario’s `context`. The agent generates only the final reply.
- **Multiple turns** — Put each input and its expectations in a `turns` array. The evaluator runs the turns in order, carries forward the agent’s actual replies and tool history, and grades the whole conversation once.

In this fixed-history example, the supplied reply tells the agent who “he” refers to. Each message needs a `system`, `user` or `assistant` role and nonblank content. The last message must come from the user.

```json
{
  "id": "nathan-follow-up",
  "input": {
    "messages": [
      { "role": "user", "content": "Who were we discussing?" },
      { "role": "assistant", "content": "Nathan Reed." },
      { "role": "user", "content": "Where does he work?" }
    ],
    "profiles": ["nathan-reed-fixture"]
  },
  "expectedResponse": "The profile lists Nathan Reed as a Research Fellow at Open Commons."
}
```

In this ongoing conversation, the assistant has to resolve “that lunch” from its own first reply. Each turn can use `input.question` or append `input.messages` to the existing history.

```json
{
  "id": "mira-lunch",
  "turns": [
    {
      "input": { "question": "When did I last speak with Mira?" },
      "expectedResponse": "At the London AI lunch on 4 October 2026."
    },
    {
      "input": { "question": "What did we discuss at that lunch?" },
      "expectedResponse": "Practical AI tools during Mira's London visit."
    }
  ]
}
```

Earlier user messages, assistant replies, tool calls and results carry forward. System messages apply only to the current turn.

### Inputs

For the `current-role` example, `prepare` looks up the contact and calls Evelyn's prompt builder. In `inputs.json`, the case ID is now a key. Look under `messages` to see the text the agent will receive.

```json
{
  "configuration": { "model": "gpt-5.6-luna" },
  "cases": {
    "current-role": {
      "messages": [
        { "role": "user", "content": "Company: Common Thread Studio\nJob title: Research Lead" }
      ]
    }
  }
}
```

The full file also holds the instructions, system messages, tools, expectations and database hashes. Check `preparation` for the source scenario, build and timestamp. A case without `messages` or `turns` was skipped by the agent's eligibility checks.

### Variants

To try another model with the same prompt, save this as `candidate.json` and pass it to `run` with `--compare candidate.json`.

```json
{ "configuration": { "model": "gpt-6-luna" } }
```

Each patch starts from the same inputs. You can change `configuration` or replace a case's [messages](#comparing-instructions-tools-or-messages). Omitted fields stay unchanged, objects merge by key, `null` removes a key and arrays replace the entire sequence except for `turns`.

The evaluator matches turns by position, so include one entry per original turn. This variant rephrases only the follow-up in the [`mira-lunch` conversation](#conversational-agents). The first `{}` keeps “When did I last speak with Mira?” unchanged. The evaluator still runs that turn and carries its reply into the second turn.

```json
{
  "cases": {
    "mira-lunch": {
      "turns": [
        {},
        { "messages": [{ "role": "user", "content": "What did we talk about then?" }] }
      ]
    }
  }
}
```

Use inline `instructions`, `description` and `content` or their file equivalents, `instructionsFile`, `descriptionFile` and `contentFile`. Paths are relative to the file declaring them. A file containing `agent` replaces the entire baseline for that variant. Comparisons require the same agent, case IDs and expectations.

Scenarios and variants accept comments and trailing commas. Use `.jsonc` for commented files. Generated files are strict JSON.

### Results

`run` writes one file per variant and repetition. Check `request` to confirm which model ran, then find the case in `answers`.

```json
{
  "execution": { "name": "candidate" },
  "request": { "configuration": { "model": "gpt-6-luna" } },
  "answers": {
    "current-role": {
      "status": "passed",
      "output": {
        "contact": { "primaryCompany": "Common Thread Studio" },
        "summary": "Mira leads research at Common Thread Studio."
      }
    }
  }
}
```

Here, `passed` means the company matched. The summary still needs a grade. For an assistant question, read `finalMessage` for the answer and `toolCalls` for the lookups behind it.

Prepared inputs and results preserve an explicit `turns` array even for one turn. Each entry in `answers.<id>.turns` records its own reply and tool activity. The case totals cover the whole conversation.

### Rubrics and Grades

`grade` applies a Markdown rubric such as [answer quality](Resources/Rubrics/quality.md) or [retrieval](Resources/Rubrics/retrieval.md). Each entry in `comparisons` points back to one result file.

```json
{
  "comparisons": [
    {
      "resultsFile": "results-20261218T091530123Z-candidate.json",
      "average": 10,
      "averageMetrics": { "toolCalls": 0, "toolRounds": 0, "totalTokens": 850 },
      "cases": {
        "current-role": {
          "status": "graded",
          "assessment": { "score": 10, "reason": "The summary gives the correct role and company." }
        }
      }
    }
  ]
}
```

Read the reason alongside the score. Here the judge accepted "leads research" for "Research Lead". A missing answer or failed grade has no score. A valid zero counts toward the average.

Each comparison stores the mean score in `average` and the [performance averages](#comparing-scores-and-performance) in `averageMetrics`. These include `toolCalls`, `toolRounds`, `inputTokens`, `outputTokens`, `totalTokens`, `modelMs`, `databaseMs` and `retries`. A token average is omitted if any included case lacks that count. If no case was graded in every run, both averages are omitted.

### Reading the Evidence

```text
current-role/
  inputs.json
  Results/
    results-20261218T091530123Z-base.json
    results-20261218T091530123Z-candidate.json
  Grades/
    grades-20261218T092000456Z-quality.json
```

The timestamp is in UTC. Each repetition shares one timestamp across its variants. Use `--output` to name an inputs or grades file and `--output-directory` to choose the results folder.

- **Wrong answer?** Check the input first. If the new company was missing from the prompt, inspect the source data and prompt builder. If it was present, compare the instructions and answers.
- **Different scores?** The first result supplied to `grade` is the baseline. Globs expand in filename order. Averages cover only cases graded successfully in every file. `changedAnswers` tracks wording changes, including harmless ones.
- **More lookups?** Compare the length of `toolCalls` with `toolRounds`. Several queries can happen in one round. `rounds` shows visible intermediate messages and token usage. Reasoning traces are excluded.

Review prompts and tool results for sensitive data before sharing any files.

## Configuration

The evaluator reads provider credentials and agent defaults from the `Evelyn` section described in the [Core project README](../../src/Summerdawn.Evelyn/README.md#configuration). Fixture services use a separate synthetic configuration.

### Configuration Precedence

The evaluator loads settings in the following order, with later sources overriding earlier ones:

1. **Embedded default settings** — [Server defaults](../../src/Summerdawn.Evelyn.Server/appsettings.Default.json) embedded at build time, unless skipped with `--no-default-settings`.
2. **Working-directory settings file** — `appsettings.json` in the current working directory, if present.
3. **Application-data settings file** — `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`, if present and no explicit settings files are supplied.
4. **Explicit settings files** — Files passed with `--settings`, in argument order.
5. **Environment variables** — For example, `Evelyn__Agents__Types__Assistant__Model` overrides the assistant model in settings files.

Pass `--settings` on each command that needs custom settings. Relative paths must stay within the current working directory or its subdirectories. Use an absolute path for files outside that directory.
