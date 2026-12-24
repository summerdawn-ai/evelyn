# Tool Descriptions

This folder contains the descriptions Evelyn passes to the model alongside each function's name and parameter schema.

## Format

Start with a sentence describing the action. Explain when to call the tool, what it returns and which restrictions apply. Omit the tool title and a separate task heading.

Keep short descriptions in plain paragraphs or bullets. For longer descriptions, use headings such as **Queryable Tables** and **Query Guidance**. Use backticks for identifiers and include an example only when it resolves ambiguity.

## Example

```markdown
Delete an inbound sharing grant by its `id`.

Confirm deletion without repeating the grant ID, API key or internal payload.
```
