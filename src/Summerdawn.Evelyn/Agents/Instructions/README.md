# Agent Instructions

This folder contains the instructions Evelyn sends to each agent.

## Format

Start with a title and a short introduction that states the agent’s role and objective. For refinement agents, describe the expected result before the decision rules. Explain what evidence the agent may use and how it should make decisions.

Do not mention the tools available to the agent. Describe each tool’s purpose, parameters and restrictions in its [tool description](../Tools/Descriptions/README.md).

Use descriptive headings up to three levels deep, bullets for related rules and backticks for identifiers. End interactive agent instructions with **Response Rules** and refinement agent instructions with **Response Format**.

Start every **Response Format** section with the exact opening paragraph shown below. Put any additional instructions in a separate paragraph before the JSON block. Use angle brackets for variable text, keep fixed values literal and use valid JSON numbers and Booleans for examples.

## Example

This is an example of instructions for a refinement agent:

````markdown
# Contact Attribution Agent

Decide which calendar event, if any, explains how the user first met a contact. Return the event ID, your confidence and brief supporting evidence.

## Decision Rules

- Choose at most one event from the supplied candidates.
- Return `null` for all three fields when no event fits.

## Response Format

Return your response as valid JSON with exactly this shape. The values shown are examples. Choose values according to the rules above. Return only the JSON object, with no other text.

```json
{
  "interactionId": "<interaction ID>",
  "confidence": 0.82,
  "evidence": "<short factual reason grounded in the event and timing>"
}
```
````
