# Attributes and Notes

This document defines the agreed attribute and note model for Evelyn's current implementation pass.

## Overview

Evelyn stores two different kinds of information:

1. **Notes** for verbatim or near-verbatim prose.
2. **Attributes** for normalized searchable facts.

The logical model is shared across contacts and interactions, but the physical tables stay separate:

- `ContactAttribute`
- `InteractionAttribute`
- `ContactNote`
- `InteractionNote`

## Attributes

An attribute is a structured statement about its owner.

Examples:

- a contact **likes** eels
- a contact **grew up in** Australia
- an interaction was **about** AI
- a contact was **created in Outlook on** 2024-01-12

### Columns

The same logical columns apply to both contact and interaction attributes. Only the owner foreign key changes.

| Column | Purpose | Notes |
| --- | --- | --- |
| `Id` | Row identifier | String ID |
| `ContactId` / `InteractionId` | Owner reference | Physical column differs by table |
| `Type` | Broad attribute family | Fixed app-defined enum serialized as string |
| `Value` | Canonical human-friendly value | Normalized for display and reuse |
| `Relation` | Meaning of the relationship to the value | Open normalized kebab-case vocabulary |
| `ObservedUtc` | When the fact was observed or stated | Separate from row-lifetime timestamps |
| `Stability` | Expected stability of the fact | Fixed app-defined enum serialized as string |
| `SourceMethod` | Production method that produced the attribute | Fixed app-defined enum serialized as string |
| `SourceKind` | Source category that produced the attribute | Fixed app-defined enum serialized as string |
| `SourceConfidence` | Confidence score | Used for inferred or imported facts where helpful |
| `SourceEvidence` | Short explanation of why the fact exists | Optional proof hint |
| `CreatedUtc` | Row creation timestamp | Evelyn-managed row lifetime |
| `LastUpdatedUtc` | Row update timestamp | Useful when rows are edited rather than replaced |

### Attribute Types

`Type` is a fixed application-defined list. The initial set is intentionally small and shared across contacts and interactions.

| Type | Meaning | Notes |
| --- | --- | --- |
| `Topic` | A concept, interest, theme, or subject | Also used for things like foods or hobbies when the value is the concept itself |
| `Location` | A place | City, region, country, venue, and similar location values |
| `Person` | A person related to the owner | Use `Self` when the relationship is between the contact and the user |
| `Organization` | An organization the owner is connected to | Employer, client, university, association, and similar |
| `Occupation` | A profession, role, or job identity | Use when the value is the role itself rather than the organization |
| `Date` | A date-valued fact | Connection date, contact creation date, and similar |

### Value

`Value` is the canonical human-friendly value for the attribute.

Examples:

- `AI`
- `Australia`
- `Self`
- `Swisscom`
- `Software Architect`
- `Zurich`
- `Eels`
- `2026-05-20`

`Value` should already be normalized for reuse and close to display-ready form.

There is no qualifier column. If disambiguation is needed, it lives in `Value`, for example `Turkey (Country)` or `Turkey (Food)`.

### Relation

`Relation` is the main semantic field.

It explains how the owner relates to the value. It is not a closed enum, but it should be normalized to avoid needless variants.

Store relations in **kebab-case**.

Examples:

- `about`
- `likes`
- `grew-up-in`
- `lives-in`
- `works-in`
- `invests-in`
- `linkedin-connected-on`

### Stability

`Stability` is a fixed application-defined list.

Current values:

- `Transient`
- `Durable`
- `Permanent`

Use it to distinguish between:

- passing meeting themes
- recurring but revisable signals
- durable factual statements

### Contact Attributes

Contact attributes describe facts about the person.

Typical uses:

- interests and topics
- locations
- people and relationships
- organizations
- occupations
- imported source dates such as LinkedIn connection date and Outlook contact creation date

When the role itself is the fact, use `Occupation`.

When the organization itself is the fact, use `Organization`.

If both are known, store both as separate attributes rather than forcing them into one row.

Example rows:

| Type | Value | Relation | Stability |
| --- | --- | --- | --- |
| `Topic` | `Eels` | `likes` | `Durable` |
| `Location` | `Australia` | `grew-up-in` | `Permanent` |
| `Topic` | `AI` | `works-in` | `Durable` |
| `Person` | `Self` | `friend` | `Durable` |
| `Person` | `Samantha` | `married-to` | `Permanent` |
| `Organization` | `Swisscom` | `worked-at` | `Durable` |
| `Occupation` | `Software Architect` | `worked-as` | `Durable` |
| `Date` | `2026-05-20` | `linkedin-connected-on` | `Permanent` |
| `Date` | `2024-01-12` | `outlook-contact-created-on` | `Permanent` |

### Interaction Attributes

Interaction attributes describe what the interaction was about.

In practice they will probably be dominated by `Topic`, but they still use the same shared schema.

Typical uses:

- topics discussed
- organizations or products the interaction was about
- locations relevant to the interaction
- people explicitly relevant to the interaction when needed

Example:

- “We talked about childhood and Marco mentioned he grew up in Australia.”

Recommended storage:

- interaction attributes: `Topic / Childhood / about`
- contact attributes: `Location / Australia / grew-up-in`

`Australia` should not be stored as an interaction topic unless the interaction was actually about Australia as a topic.

### Recalculation

Interaction attributes are written from interaction enrichment.

Contact attributes are recalculated from:

- contact source data
- current contact state
- aggregated interaction evidence

That means many contact attributes are fuzzy aggregate outputs rather than deterministic projections from one source row.

## Notes

Notes preserve prose. They are readable, searchable, and kept separate from the structured attribute model.

### Shared Note Columns

The same logical columns apply to both contact and interaction notes. Only the owner foreign key changes.

| Column | Purpose | Notes |
| --- | --- | --- |
| `Id` | Row identifier | String ID |
| `ContactId` / `InteractionId` | Owner reference | Physical column differs by table |
| `Type` | Note category | Fixed app-defined enum serialized as string |
| `SourceKind` | Source category that produced the note | Fixed app-defined enum serialized as string |
| `SourceMethod` | Production method that produced the note | Fixed app-defined enum serialized as string |
| `Text` | Main note content | Verbatim or lightly cleaned prose |
| `ObservedUtc` | When the note was observed or authored | Optional but useful for timeline reasoning |
| `CreatedUtc` | Row creation timestamp | Evelyn-managed row lifetime |
| `LastUpdatedUtc` | Row update timestamp | Useful for editable notes |

Current note types:

- `UserNote`
- `ImportedNote`
- `MeetingMemo`
- `ProfileExcerpt`

### Contact Notes

Contact notes preserve prose such as:

- imported Outlook notes
- manual notes like “met at GenEx conference”
- freeform contextual reminders

### Interaction Notes

Interaction notes preserve prose attached to an interaction.

Typical flow:

1. Outlook creates a calendar event such as “Coffee with Nathan.”
2. The user later adds a long note describing what was discussed.
3. Evelyn stores that prose as an `InteractionNote`.
4. Enrichment reruns over the interaction plus the note.
5. Evelyn updates the interaction summary and the LLM-owned interaction and contact attributes affected by the new evidence.

### Preservation Rules

- user notes are preserved
- imported notes are preserved
- agent reruns do not silently delete user prose
- LLM-owned attributes may be replaced as a scoped set for one owner
- user-entered structured facts are preserved

## Examples

### “Marco likes eels.”

Store as:

- `ContactNote.Text = "Marco likes eels."`
- `ContactAttribute { Type = Topic, Value = Eels, Relation = likes, Stability = Durable }`

### “I had coffee with Marco and we talked about eels and he mentioned that he grew up in Australia.”

Store as:

- `InteractionNote.Text = "<full user note>"`
- `Interaction.Summary = "Coffee with Marco about food and childhood."`
- `InteractionAttribute { Type = Topic, Value = Food, Relation = about, Stability = Transient }`
- `InteractionAttribute { Type = Topic, Value = Childhood, Relation = about, Stability = Transient }`
- `ContactAttribute { Type = Location, Value = Australia, Relation = grew-up-in, Stability = Permanent }`

### “Actually Marco is a good friend, not a weak connection.”

Store as:

- `ContactNote.Text = "Marco is a good friend, not a weak connection."`
- `ContactAttribute { Type = Person, Value = Self, Relation = friend, Stability = Durable }`

### “Nathan is a friend of mine and he is married to Samantha.”

Store as:

- `ContactAttribute { Type = Person, Value = Self, Relation = friend, Stability = Durable }`
- `ContactAttribute { Type = Person, Value = Samantha, Relation = married-to, Stability = Permanent }`

### “He used to work as a software architect for Swisscom.”

Store as:

- `ContactAttribute { Type = Occupation, Value = Software Architect, Relation = worked-as, Stability = Durable }`
- `ContactAttribute { Type = Organization, Value = Swisscom, Relation = worked-at, Stability = Durable }`

### Imported Source Dates

Store as contact attributes, not as fake interactions:

- `ContactAttribute { Type = Date, Value = 2026-05-20, Relation = linkedin-connected-on, Stability = Permanent }`
- `ContactAttribute { Type = Date, Value = 2024-01-12, Relation = outlook-contact-created-on, Stability = Permanent }`
