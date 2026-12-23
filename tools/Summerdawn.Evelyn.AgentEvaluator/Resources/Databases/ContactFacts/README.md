# Contact Facts

Use [contact enrichment](../../Scenarios/contact-enrichment-facts.json) and [contact rollup](../../Scenarios/contact-rollup-facts.json) to compare how the two agents interpret the same fictional contacts. See the [database guide](../README.md) to rebuild the snapshots from the [seed scripts](Scripts/).

The cases start from fixed snapshots, not the preceding case's output. The raw database contains address book records. The derived database includes already summarized interactions, saved profile fields, relationship history and attributes from both agents.

| Case | What to check across both agents |
| --- | --- |
| `new-mail` | A March email announces a move from Lime Press to North Mill. Compare the new tag with the old profile, summary and current employer tag. |
| `stale` | The same transition is already recorded by rollup on a different contact. Reprocessing the unchanged 2021 address book should not undo it. |
| `reverse` | A September profile supersedes a more confident March email. The job at North Mill was real but ended. |
| `parallel` | The email explicitly preserves the primary job. The second role belongs alongside it, not in its place. |
| `sparse` | Preserve the saved public excerpt and interest despite missing profile fields and ten acknowledgments. The original project is interaction eleven counting backwards. |
| `topics` | A manual tag, personal note and email agree. Keep the user's own evidence and imported label intact. A sponsor's product is not an interest. |
| `correction` | Both agents saved the same incorrect childhood location. Correct the tags and prose without treating the error as history. |

For a shared-state experiment, run the agents in both orders on fresh copies. Save the first response before preparing the second prompt, then repeat the first review. Compare current and historical attributes, primary company, profile summary, relationship history and the provenance of unchanged facts. The evaluator alone does not apply responses to the database.

The partial window depends on the review date. Check for `History: Partial` and `10 of 11` in the prepared rollup. To exercise that path in a later review period, set Kit Marsh's `LastRollupUtc` to the current review time on a temporary copy before preparation.
