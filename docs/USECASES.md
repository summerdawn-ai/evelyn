# Use Cases

This document collects concrete user-facing use cases for Evelyn and the product capabilities they depend on.

## Core Use Cases

### Queries

| Use case | Required capabilities | Notes |
| --- | --- | --- |
| "I have 10,000 LinkedIn contacts, figure out the 100 most important ones and tell me where I met them" | Contact strength; Contact interaction history (inferred, by timeline) | - Heuristic: anchor on earliest meaningful interaction, then look for nearby calendar events.<br>- If nothing plausible is found, say "I don't know." |
| "Where do I know Joel from?" | Contact interaction history (inferred, by timeline) | - Cast the net wider: inspect message content and events farther out.<br>- Return lower-confidence guesses as possibilities. |
| "I need a DJ for our wedding, who should I ask for contacts?" | Contact interests; Contact strength; Agentic interpretation/fuzzy search | - Needs fuzzy matching over interests, notes, and profile hints (for example jam sessions or artist/music-producer titles).<br>- Could improve with extra enrichment sources such as public Instagram profiles. |
| "Who do I know who's into AI?" | Contact interests | - Invest in interest extraction from interaction history and LinkedIn bios.<br>- Recent AI-themed events can provide a useful extra signal. |
| "I'm gonna be in London next week, who could I have lunch with?" | Contact strength; Contact location | - The agent should also consider the likely usefulness of the meeting, not just strength and location. |
| "Find out where Marco is working now" | External tools (MCP); Contact identities | - Retrieve current public profile information using a reliable LinkedIn profile URL. |

### Reminders

| Use case | Required capabilities |
| --- | --- |
| "Remind me to contact my most important recruiters once a month" (or automatically from user's indicated goals) | Contact categorization; Contact strength; Contact interaction history |

### Updates

| Use case | Required capabilities |
| --- | --- |
| "I just had lunch/a phone call with Marco and we talked about xyz" | Contact interests (write); Contact interaction history (write) |
| "Actually Marco is a good friend, not a weak connection" | Contact notes (write); Contact strength (recalculate) |

## Federation Use Cases

Federation lets one person's Evelyn ask another person's Evelyn a question over A2A. The remote owner keeps the graph locally and decides what the caller may ask through a plain-language sharing policy; federation returns an answer rather than copying graph data into the caller's database.

### Grant

| Use case | Granted policy |
| --- | --- |
| "Give Nathan access to my business contacts for the next month." | Access to contacts categorized as 'Professional', with expiration date |

### Read

| Use case | Required policy |
| --- | --- |
| "Does Nathan know any recruiters?" | Access to contacts and contact categorization needed to identify recruiters |
| "Are any of my peers friends with investors? Give me their contact details" | Access to contacts, contact categorization, contact strength, contact identities |

## Claw Use Cases

| Use case | Required skills |
| --- | --- |
| Execute all core use cases above | Evelyn |
| "Find my five most important recruiters on Evelyn, and draft an email to them that I'm looking for a new project." | Evelyn; Email draft |
| _I see on his calendar that Bjorn has free time on Wednesday, let me check who he could have lunch with._ | Calendar read; Evelyn |
| _I see on his calendar that Bjorn had lunch with Marco, let me ask him what they talked about so I can update the history._ | Calendar read; Evelyn |
| _I see in Evelyn that a bunch of contacts were updated with additional notes and interests. Let me update the Microsoft contacts to reflect this._ | Evelyn; Contacts write |

## Out-of-Scope Use Cases

Evelyn does not manage calendars, contacts, or email in external systems directly - it only reads such data through local imports. External tools are meant to be used to read additional information, not to write anything back.

Calendar and contact write-back would be done by another agent such as Claw, as described in the Claw use cases above.
