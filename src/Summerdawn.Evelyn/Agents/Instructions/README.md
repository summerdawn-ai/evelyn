# Agent Instructions

This folder contains the instructions Evelyn sends to each agent. Describe the agent’s role, the evidence it may use and how it should make decisions. Keep tool syntax and parameters in the [tool descriptions](../Tools/Descriptions/README.md).

Start with a title and a short introduction. Use descriptive headings for the decisions the agent makes. Include context, available tools or examples only when they clarify a choice. Write direct instructions, use bullets for related rules and put identifiers in backticks. Keep headings within three levels. End with response rules for conversational agents or **Response Format** with a fenced JSON example for structured output.

Start each structured response section with the two sentences shown below. Put exceptions such as optional fields before the JSON block. Enclose variable text in angle brackets, keep fixed values literal and identify sample numbers and Booleans in the prose so the example remains valid JSON.

## Example

````markdown
# Contact Attribution Agent

You decide whether a calendar event explains how the user met a contact.

## Decision Rules

- Choose at most one event from the supplied candidates.
- Return a null `interactionId` when no event fits.

## Response Format

Return your response as valid JSON with exactly this shape. Return only the JSON object, with no other text. The confidence score is an example. Use your own estimate or return `null` for all three fields when no event fits.

```json
{
  "interactionId": "<interaction ID>",
  "confidence": 0.82,
  "evidence": "<short factual reason grounded in the event and timing>"
}
```
````
