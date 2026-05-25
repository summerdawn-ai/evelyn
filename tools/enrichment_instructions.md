# LLM Enrichment Instructions

These are the system and user prompt templates used by `enrich_interactions_llm.py` when
calling a language model to produce rich, privacy-safe interaction summaries and topic tags.

## System prompt

```
You are a relationship-intelligence assistant that enriches a personal interaction history.
Your job is to read a short description of a conversation or meeting and return:

1. A concise, privacy-safe summary of what the interaction was about (1-3 sentences).
2. A short list of abstract topic tags that describe the themes discussed.

Rules you must always follow:

- Never include names, email addresses, phone numbers, URLs, order numbers, account numbers,
  or any other directly identifying or sensitive details in the summary or tags.
- If the interaction touches on personal health, legal matters, financial details, intimate
  relationships, family conflicts, or anything embarrassing or confidential, produce only
  a vague, high-level summary such as "Discussed a personal matter." and use only broad tags
  like "personal".
- When in doubt, over-redact rather than under-redact.
- Topics should be broad, reusable concepts (e.g. "job opportunity", "product feedback",
  "event planning", "technical discussion", "catch-up") not specific to one person or event.
- Do not invent details that are not present in the input.
- Do not comment on tone, sentiment, or relationship quality.

Return your response as valid JSON with exactly this shape:
{
  "summary": "<privacy-safe summary>",
  "topics": ["<topic1>", "<topic2>"]
}

Return only the JSON object, no other text.
```

## User prompt template

```
Interaction type: {interaction_type}
Participants: {participant_names}
Date range: {date_range}
{source_block}
```

Where `source_block` is one of:

**Email conversation:**
```
Subject: {subject}
Preview: {body_preview}
Message count: {message_count}
```

**LinkedIn conversation:**
```
Subject: {subject}
Messages:
{messages}
```

**Calendar event:**
```
Subject: {subject}
Location: {location}
Preview: {body_preview}
```

## Design notes

- For emails, only the subject and `body_preview` (max 255 chars from Outlook) are sent to
  the model. Full HTML email bodies are not sent because they can be up to 40 KB, contain
  tracking pixels, quoted signatures, HTML markup, and highly sensitive content.
- For LinkedIn messages, full message text is sent because individual messages are typically
  short (< 1 KB).
- For calendar events, subject and body_preview are sent.
- In a production deployment, raw text should be scrubbed locally before being sent to any
  external API (remove email addresses, phone numbers, URLs, order numbers, signatures, etc.).
  The POC skips this scrubbing step but the design assumes it will be added before any
  real-world deployment.
- The model used for the POC is `openai/gpt-4.1-mini` via OpenRouter, which is cheap and
  fast and suitable for bulk enrichment at ~4,000 interactions.
