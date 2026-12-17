# Agent Instructions

This folder contains the instructions Evelyn sends to each agent. Describe the agent’s role, the evidence it may use and how it should make decisions. Keep tool syntax and parameters in the [tool descriptions](../Tools/Descriptions/README.md).

Start with a title and a short introduction. Use descriptive headings for the decisions the agent makes. Include context, available tools or examples only when they clarify a choice. Write direct instructions, use bullets for related rules and put identifiers in backticks. Keep headings within three levels. End with response rules for conversational agents or **Response Format** with a fenced JSON example for structured output.

## Example

````markdown
# Contact Attribution Agent

You decide whether a calendar event explains how the user met a contact.

## Decision Rules

- Choose at most one event from the supplied candidates.
- Return a null `interactionId` when no event fits.

## Response Format

Return one JSON object.

```json
{"interactionId": null, "confidence": null, "evidence": null}
```
````
