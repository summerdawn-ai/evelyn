#!/usr/bin/env python3

"""Second-pass LLM enrichment for the Evelyn interaction history.

Reads interactions from the enriched database, fetches minimal raw source text
from the raw ingest database, calls an LLM via the OpenAI-compatible chat
completions API (OpenRouter by default), and writes back:

  - keeps interactions.description as the deterministic source-side description
  - a privacy-safe summary onto interactions.summary
  - one row per extracted topic into interaction_attributes

Progress is tracked per interaction so reruns skip rows that already have a
persisted summary, and each completed worker result is written to SQLite
immediately.

Usage:
    python tools/enrich_interactions_llm.py [--limit N] [--type email_conversation|linkedin_conversation|calendar_event]

Requires:
    OPENROUTER_API_KEY environment variable
    pip install openai   (or: pip install openai --quiet)
"""

from __future__ import annotations

import argparse
import json
import os
import random
import sqlite3
import sys
import textwrap
import time
from concurrent.futures import ThreadPoolExecutor, as_completed
from datetime import UTC, datetime
from pathlib import Path

# Ensure UTF-8 output on Windows consoles that default to cp1252
if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")


# ---------------------------------------------------------------------------
# Configuration
# ---------------------------------------------------------------------------

DEFAULT_MODEL = "openai/gpt-4.1-mini"
DEFAULT_BASE_URL = "https://openrouter.ai/api/v1"
DEFAULT_WORKERS = 5
MAX_EMAIL_MESSAGES = 10       # first N + last N messages per thread (deduped)
MAX_EMAIL_CHARS_PER_MSG = 255 # body_preview from Graph is already ≤255 chars, clean plain text
MAX_LINKEDIN_MESSAGES = 8
MAX_LINKEDIN_CHARS_PER_MSG = 300
PREFETCH_PROGRESS_EVERY = 100
LLM_CALL_MAX_RETRIES = 5
LLM_ENRICHMENT_SOURCE = "llm"
PROGRESS_ATTRIBUTE_TYPE = "llm_enriched"

SYSTEM_PROMPT = textwrap.dedent("""\
    You are a relationship-intelligence assistant that enriches a personal interaction history.
    Your job is to read a short description of a conversation or meeting and return:

    1. A recognizable summary of what the interaction was about (1-3 sentences).
    2. A short list of abstract topic tags that describe the themes discussed.

    Rules you must always follow:

    - Keep participant names in the summary when they help identify the interaction.
    - ALWAYS use first names only. Write "Ada", not "Ada Langenfeld". Write "Björn", not "Björn Jarisch".
    - The only exception: if this same interaction involves two different people who share the same first
      name (e.g. two people both named "Daniel"), use the surname for those two people only to tell them
      apart. In every other case, first name only — no exceptions.
    - The prompt may contain full names as metadata; ignore the surnames when writing the summary.
    - Never copy surnames from email signatures, forwarded headers, quoted text, or message
      metadata. Even when a full name appears in the raw message content, write only the first name.
    - Never include email addresses, phone numbers, URLs, order numbers, account numbers, or
      other technical identifiers in the summary or tags.
    - Do not include names in topics. Topics should stay broad and reusable concepts such as
      "job opportunity", "product feedback", "event planning", "technical discussion", or
      "catch-up".
    - If the interaction touches on personal health, legal matters, financial details, intimate
      relationships, family conflicts, or anything embarrassing or confidential, produce only
      a vague, high-level summary such as "Discussed a personal matter." and use only broad tags
      like "personal". In those cases, omit names as well.
    - Write for recognizability rather than minimum length. Slightly verbose summaries are fine
      if they help the user remember the specific interaction.
    - Avoid generic meta phrasing such as "Scheduled a", "Had a", "Attended a", "An email was sent",
      "The email conversation involved", "The conversation involved", "A LinkedIn conversation discussing",
      or "A LinkedIn message was sent".
    - Prefer direct patterns such as "Email from X about ...", "Email to X about ...",
      "Email exchange with X about ...", "Discussion with X about ...", "Invitation to ...",
      or a direct event description anchored on names and the concrete topic.
    - For calendar items, if the user role is organizer, describe the event directly instead of
      saying it was scheduled. If the user role is invitee and attendance is unclear, "Invitation to ..."
      is acceptable. If the event is clearly a past attended event, "Attended ..." is acceptable.
    - Use message direction and role metadata when it is provided.
    - If the source contains little substance beyond a title or invitation, write a short,
      recognizable summary based on the title, names, direction, and role rather than padding
      with generic filler.
    - Do not invent details that are not present in the input.
    - Do not comment on tone, sentiment, or relationship quality.

    Return your response as valid JSON with exactly this shape:
    {
      "summary": "<recognizable summary>",
      "topics": ["<topic1>", "<topic2>"]
    }

    Return only the JSON object, no other text.
""")


# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

def utc_now() -> str:
    return datetime.now(UTC).replace(microsecond=0).isoformat().replace("+00:00", "Z")


def configure_connection(conn: sqlite3.Connection) -> None:
    conn.execute("PRAGMA journal_mode = WAL;")
    conn.execute("PRAGMA foreign_keys = ON;")


def format_date_range(started: str | None, ended: str | None) -> str:
    if not started:
        return "unknown date"
    if not ended or ended == started:
        return started[:10]
    return f"{started[:10]} to {ended[:10]}"


def normalize_name(value: str | None) -> str:
    if not value:
        return ""
    return " ".join(value.replace(",", " ").casefold().split())


def extract_first_name(value: str | None) -> str:
    if not value:
        return ""

    compact = " ".join(value.split())
    if not compact:
        return ""

    if "," in compact:
        after_comma = compact.split(",", 1)[1].strip()
        if after_comma:
            return after_comma.split()[0]

    return compact.split()[0]


def build_name_keys(name: str | None) -> set[str]:
    normalized = normalize_name(name)
    if not normalized:
        return set()

    tokens = normalized.split()
    keys = {normalized}
    if tokens:
        keys.add(tokens[0])
        keys.add(tokens[-1])
    return keys


def names_overlap(name: str | None, candidate_names: list[str]) -> bool:
    if not name:
        return False

    name_keys = build_name_keys(name)
    if not name_keys:
        return False

    candidate_keys: set[str] = set()
    for candidate in candidate_names:
        candidate_keys.update(build_name_keys(candidate))
    return bool(name_keys & candidate_keys)


def infer_direction(messages: list[dict] | None, participant_names: list[str], sender_key: str) -> str | None:
    if not messages:
        return None

    participant_sent = False
    user_sent = False
    for message in messages:
        sender_name = str(message.get(sender_key) or "").strip()
        if not sender_name:
            continue

        if names_overlap(sender_name, participant_names):
            participant_sent = True
        else:
            user_sent = True

    if participant_sent and user_sent:
        return "mixed"
    if participant_sent:
        return "incoming"
    if user_sent:
        return "outgoing"
    return None


def infer_calendar_user_role(organizer_name: str | None, participant_names: list[str]) -> str | None:
    if not organizer_name:
        return None
    return "invitee" if names_overlap(organizer_name, participant_names) else "organizer"


def build_display_name_map(names: list[str | None]) -> dict[str, str]:
    first_name_counts: dict[str, int] = {}
    unique_names: list[str] = []
    seen: set[str] = set()

    for name in names:
        clean = str(name or "").strip()
        if not clean:
            continue

        normalized = normalize_name(clean)
        if normalized in seen:
            continue

        seen.add(normalized)
        unique_names.append(clean)

        first_name = extract_first_name(clean).casefold()
        if first_name:
            first_name_counts[first_name] = first_name_counts.get(first_name, 0) + 1

    display_name_map: dict[str, str] = {}
    for name in unique_names:
        first_name = extract_first_name(name)
        if not first_name:
            display = name
        elif first_name_counts.get(first_name.casefold(), 0) > 1:
            display = name
        else:
            display = first_name

        display_name_map[normalize_name(name)] = display

    return display_name_map


def preferred_display_name(name: str | None, display_name_map: dict[str, str]) -> str:
    if not name:
        return ""

    clean = str(name).strip()
    if not clean:
        return ""

    normalized = normalize_name(clean)
    preferred = display_name_map.get(normalized)
    if preferred:
        return preferred

    first_name = extract_first_name(clean)
    return first_name or clean


def build_user_prompt(
    interaction_type: str,
    participant_names: list[str],
    started_at: str | None,
    ended_at: str | None,
    description: str | None,
    subject: str | None,
    cal_preview: str | None,
    email_messages: list[dict] | None,
    linkedin_messages: list[dict] | None,
    location: str | None,
    organizer_name: str | None,
) -> str:
    prompt_names: list[str | None] = [*participant_names, organizer_name]
    if email_messages:
        prompt_names.extend(str(msg.get("sender_name") or "").strip() for msg in email_messages)
    if linkedin_messages:
        prompt_names.extend(str(msg.get("from_name") or "").strip() for msg in linkedin_messages)

    display_name_map = build_display_name_map(prompt_names)
    display_participants = [preferred_display_name(name, display_name_map) for name in participant_names]
    display_participants = [name for name in display_participants if name]
    display_organizer = preferred_display_name(organizer_name, display_name_map)

    parts: list[str] = []
    parts.append(f"Interaction type: {interaction_type.replace('_', ' ')}")
    if display_participants:
        parts.append(f"Participants: {', '.join(display_participants)}")
        if len(display_participants) == 1:
            parts.append(f"Primary counterpart: {display_participants[0]}")
    parts.append(f"Date range: {format_date_range(started_at, ended_at)}")
    if description:
        parts.append(f"Existing description: {description}")
    parts.append("Name preference: Use first names in the summary unless a surname is required to avoid confusion.")

    if interaction_type == "email_conversation":
        direction = infer_direction(email_messages, participant_names, "sender_name")
        if direction:
            parts.append(f"Direction: {direction}")
        if subject:
            parts.append(f"Subject: {subject}")
        if email_messages:
            parts.append(f"Message count: {len(email_messages)}")
            rendered_messages: list[str] = []
            for msg in email_messages:
                sender = preferred_display_name(msg.get("sender_name"), display_name_map) or "unknown"
                preview = (msg.get("preview") or "")[:MAX_EMAIL_CHARS_PER_MSG].strip()
                if preview:
                    rendered_messages.append(f"  - {sender}: {preview}")
            if rendered_messages:
                parts.append("Messages:")
                parts.extend(rendered_messages)

    elif interaction_type == "linkedin_conversation":
        direction = infer_direction(linkedin_messages, participant_names, "from_name")
        if direction:
            parts.append(f"Direction: {direction}")
        if subject:
            parts.append(f"Subject: {subject}")
        if linkedin_messages:
            parts.append(f"Message count: {len(linkedin_messages)}")
            rendered_messages = []
            for msg in linkedin_messages:
                sender = preferred_display_name(msg.get("from_name"), display_name_map) or "unknown"
                content = str(msg.get("content") or "")[:MAX_LINKEDIN_CHARS_PER_MSG].strip()
                if content:
                    rendered_messages.append(f"  - {sender}: {content}")
            if rendered_messages:
                parts.append("Messages:")
                parts.extend(rendered_messages)

    elif interaction_type == "calendar_event":
        user_role = infer_calendar_user_role(organizer_name, participant_names)
        if user_role:
            parts.append(f"User role: {user_role}")
        if display_organizer:
            parts.append(f"Organizer: {display_organizer}")
        if subject:
            parts.append(f"Title: {subject}")
        if location:
            parts.append(f"Location: {location}")
        if cal_preview:
            parts.append(f"Preview: {cal_preview[:MAX_EMAIL_CHARS_PER_MSG].strip()}")

    return "\n".join(parts)


# ---------------------------------------------------------------------------
# Raw source fetchers
# ---------------------------------------------------------------------------

def fetch_email_source(raw_conn: sqlite3.Connection, source_entity_id: str) -> tuple[str | None, list[dict], int]:
    """Returns (most common subject, list of per-message dicts, total message count).

    Each message dict has ``sender_name`` and ``preview`` (body_preview from Graph,
    already clean plain text, ≤255 chars). Selects up to MAX_EMAIL_MESSAGES from
    the head and MAX_EMAIL_MESSAGES from the tail; for threads ≤ 2*MAX_EMAIL_MESSAGES
    all messages are included without duplication.
    """
    rows = raw_conn.execute(
        """
        SELECT m.subject, m.body_preview, p.display_name AS sender_name
        FROM email_messages m
        LEFT JOIN email_participants p
            ON p.message_id = m.message_id AND p.role = 'from'
        WHERE m.conversation_id = ?
        ORDER BY COALESCE(m.sent_at_utc, m.received_at_utc, m.created_at_utc)
        """,
        (source_entity_id,),
    ).fetchall()

    if not rows:
        return None, [], 0

    from collections import Counter
    subject_counts = Counter(
        r["subject"].strip() for r in rows if r["subject"] and r["subject"].strip()
    )
    subject = subject_counts.most_common(1)[0][0] if subject_counts else None

    total = len(rows)
    if total <= MAX_EMAIL_MESSAGES * 2:
        selected = rows
    else:
        # Head + tail, deduplicated by preview content
        seen: set[str] = set()
        selected = []
        for r in list(rows[:MAX_EMAIL_MESSAGES]) + list(rows[-MAX_EMAIL_MESSAGES:]):
            key = r["body_preview"] or ""
            if key not in seen:
                seen.add(key)
                selected.append(r)

    messages = [
        {"sender_name": r["sender_name"], "preview": r["body_preview"]}
        for r in selected
    ]
    return subject, messages, total


def fetch_linkedin_source(raw_conn: sqlite3.Connection, source_entity_id: str) -> tuple[str | None, list[dict]]:
    """Returns (conversation subject, list of message dicts)."""
    rows = raw_conn.execute(
        """
        SELECT subject, conversation_title, from_name, content
        FROM linkedin_messages
        WHERE conversation_id = ?
        ORDER BY sent_at_utc
        LIMIT ?
        """,
        (source_entity_id, MAX_LINKEDIN_MESSAGES),
    ).fetchall()

    if not rows:
        return None, []

    subject = next(
        (r["conversation_title"] or r["subject"] for r in rows if r["conversation_title"] or r["subject"]),
        None,
    )
    messages = [
        {"from_name": r["from_name"], "content": r["content"]}
        for r in rows
    ]
    return subject, messages


def fetch_calendar_source(
    raw_conn: sqlite3.Connection, source_entity_id: str
) -> tuple[str | None, str | None, str | None, str | None]:
    """Returns (subject, body_preview, location, organizer_name)."""
    row = raw_conn.execute(
        """
        SELECT subject, body_preview, location_display_name, organizer_name
        FROM calendar_events
        WHERE event_id = ?
        """,
        (source_entity_id,),
    ).fetchone()

    if not row:
        return None, None, None, None
    return row["subject"], row["body_preview"], row["location_display_name"], row["organizer_name"]


# ---------------------------------------------------------------------------
# LLM call
# ---------------------------------------------------------------------------

def call_llm(client, model: str, user_prompt: str) -> tuple[str | None, list[str]]:
    """Returns (summary, topics) or (None, []) on failure.

    Retries up to LLM_CALL_MAX_RETRIES times on 429 rate-limit responses using
    exponential backoff with jitter.
    """
    from openai import RateLimitError

    delay = 2.0
    for attempt in range(LLM_CALL_MAX_RETRIES):
        try:
            response = client.chat.completions.create(
                model=model,
                messages=[
                    {"role": "system", "content": SYSTEM_PROMPT},
                    {"role": "user", "content": user_prompt},
                ],
                temperature=0.2,
                max_tokens=300,
            )
            raw = response.choices[0].message.content or ""
            raw = raw.strip()
            if raw.startswith("```"):
                raw = raw.split("```")[1]
                if raw.startswith("json"):
                    raw = raw[4:]
                raw = raw.strip()
            parsed = json.loads(raw)
            summary = str(parsed.get("summary") or "").strip() or None
            topics = [str(t).strip() for t in (parsed.get("topics") or []) if str(t).strip()]
            return summary, topics
        except RateLimitError:
            if attempt == LLM_CALL_MAX_RETRIES - 1:
                print("  429 rate limit: giving up after max retries", flush=True)
                return None, []
            wait = delay + random.uniform(0, delay * 0.2)
            print(
                f"  429 rate limit: retrying in {wait:.1f}s (attempt {attempt + 1}/{LLM_CALL_MAX_RETRIES})",
                flush=True,
            )
            time.sleep(wait)
            delay = min(delay * 2, 60)
        except Exception as exc:
            print(f"  LLM error: {exc}", flush=True)
            return None, []
    return None, []


# ---------------------------------------------------------------------------
# Main enricher
# ---------------------------------------------------------------------------

class LlmEnricher:
    def __init__(
        self,
        raw_db_path: Path,
        enriched_db_path: Path,
        model: str,
        limit: int | None,
        interaction_types: list[str] | None,
        dry_run: bool,
        workers: int,
    ) -> None:
        self.raw_db_path = raw_db_path
        self.enriched_db_path = enriched_db_path
        self.model = model
        self.limit = limit
        self.interaction_types = interaction_types or ["email_conversation", "linkedin_conversation", "calendar_event"]
        self.dry_run = dry_run
        self.workers = workers
        self.processed = 0
        self.skipped = 0
        self.errors = 0

    def run(self) -> None:
        client = None
        if not self.dry_run:
            try:
                from openai import OpenAI
            except ImportError:
                raise SystemExit("openai package is required. Run: pip install openai")

            api_key = os.environ.get("OPENROUTER_API_KEY")
            if not api_key:
                raise SystemExit("OPENROUTER_API_KEY environment variable is not set.")

            client = OpenAI(api_key=api_key, base_url=DEFAULT_BASE_URL)

        self._ensure_schema()

        # --- Phase 1: load candidates and pre-fetch all source data (serial, DB reads) ---
        with sqlite3.connect(self.enriched_db_path) as enriched_conn, \
             sqlite3.connect(self.raw_db_path) as raw_conn:
            configure_connection(enriched_conn)
            configure_connection(raw_conn)
            enriched_conn.row_factory = sqlite3.Row
            raw_conn.row_factory = sqlite3.Row

            already_done = self._load_done_ids(enriched_conn)
            self.skipped = len(already_done)

            type_placeholders = ",".join("?" * len(self.interaction_types))
            rows = enriched_conn.execute(
                f"""
                SELECT
                    i.interaction_id,
                    i.interaction_type,
                    i.description,
                    i.started_at_utc,
                    i.ended_at_utc,
                    i.location_text,
                    i.source_entity_id,
                    GROUP_CONCAT(c.display_name, ', ') AS participant_names
                FROM interactions i
                LEFT JOIN interaction_contacts ic ON ic.interaction_id = i.interaction_id
                LEFT JOIN contacts c ON c.contact_id = ic.contact_id
                WHERE i.interaction_type IN ({type_placeholders})
                GROUP BY i.interaction_id
                ORDER BY i.started_at_utc DESC
                """,
                self.interaction_types,
            ).fetchall()

            candidates = [r for r in rows if r["interaction_id"] not in already_done]
            if self.limit:
                candidates = candidates[: self.limit]

            total = len(candidates)
            print(f"Interactions to enrich: {total} (skipping {len(already_done)} already done)", flush=True)

            # Build (interaction_id, user_prompt) pairs — all DB reads happen here
            work_items: list[tuple[str, str]] = []
            for idx, row in enumerate(candidates, 1):
                iid = row["interaction_id"]
                itype = row["interaction_type"]
                subject, cal_preview, email_messages, linkedin_messages, location, organizer_name = self._fetch_source(raw_conn, itype, row)
                participant_names = [n.strip() for n in (row["participant_names"] or "").split(",") if n.strip()]
                user_prompt = build_user_prompt(
                    itype,
                    participant_names,
                    row["started_at_utc"],
                    row["ended_at_utc"],
                    row["description"],
                    subject,
                    cal_preview,
                    email_messages,
                    linkedin_messages,
                    location or row["location_text"],
                    organizer_name,
                )
                work_items.append((iid, user_prompt))
                if idx % PREFETCH_PROGRESS_EVERY == 0 or idx == total:
                    print(f"Prepared prompts: {idx}/{total}", flush=True)

        if self.dry_run:
            for iid, prompt in work_items:
                print(f"\n--- {iid[:60]} ---")
                print(textwrap.indent(prompt, "  "))
            return

        # --- Phase 2: call LLM in parallel and persist each completed result immediately ---
        print(f"Calling LLM with {self.workers} parallel workers...", flush=True)

        def call_one(item: tuple[str, str]) -> tuple[str, str | None, list[str]]:
            iid, prompt = item
            summary, topics = call_llm(client, self.model, prompt)
            return iid, summary, topics

        with sqlite3.connect(self.enriched_db_path) as enriched_conn:
            configure_connection(enriched_conn)

            with ThreadPoolExecutor(max_workers=self.workers) as executor:
                futures = {executor.submit(call_one, item): item[0] for item in work_items}
                for completed_idx, future in enumerate(as_completed(futures), 1):
                    iid, summary, topics = future.result()
                    print(f"[{completed_idx}/{total}] {iid[:60]}", flush=True)
                    if summary is None and not topics:
                        print("  → no result", flush=True)
                        self.errors += 1
                        continue

                    self._write_result(enriched_conn, iid, summary, topics)
                    self.processed += 1
                    print(f"  summary: {(summary or '')[:80]}", flush=True)
                    print(f"  topics:  {', '.join(topics) if topics else '(none)'}", flush=True)
                    print(
                        f"  persisted: processed={self.processed} remaining={total - completed_idx}",
                        flush=True,
                    )

        print(f"\nDone. processed={self.processed} skipped={self.skipped} errors={self.errors}", flush=True)

    def _ensure_schema(self) -> None:
        with sqlite3.connect(self.enriched_db_path) as conn:
            configure_connection(conn)
            conn.executescript(
                """
                CREATE TABLE IF NOT EXISTS interaction_attributes (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    interaction_id TEXT NOT NULL REFERENCES interactions(interaction_id) ON DELETE CASCADE,
                    attribute_type TEXT NOT NULL,
                    attribute_value TEXT NOT NULL,
                    confidence REAL,
                    source_method TEXT,
                    analysis_notes TEXT
                );

                CREATE INDEX IF NOT EXISTS idx_interaction_attributes_interaction
                    ON interaction_attributes(interaction_id);

                CREATE INDEX IF NOT EXISTS idx_interaction_attributes_type_value
                    ON interaction_attributes(attribute_type, attribute_value);
                """
            )

    def _load_done_ids(self, enriched_conn: sqlite3.Connection) -> set[str]:
        rows = enriched_conn.execute(
            """
            SELECT interaction_id
            FROM interactions
            WHERE summary IS NOT NULL AND TRIM(summary) != ''
            UNION
            SELECT DISTINCT interaction_id
            FROM interaction_attributes
            WHERE source_method = ? AND attribute_type = ?
            """,
            (LLM_ENRICHMENT_SOURCE, PROGRESS_ATTRIBUTE_TYPE),
        ).fetchall()
        return {r[0] for r in rows}

    def _fetch_source(
        self, raw_conn: sqlite3.Connection, itype: str, row: sqlite3.Row
    ) -> tuple[str | None, str | None, list[dict] | None, list[dict] | None, str | None, str | None]:
        """Returns (subject, cal_preview, email_messages, linkedin_messages, location, organizer_name)."""
        source_id = row["source_entity_id"]
        base_id = source_id.split("#segment")[0]

        if itype == "email_conversation":
            subject, email_messages, _count = fetch_email_source(raw_conn, base_id)
            return subject, None, email_messages, None, None, None
        elif itype == "linkedin_conversation":
            subject, messages = fetch_linkedin_source(raw_conn, base_id)
            return subject, None, None, messages, None, None
        elif itype == "calendar_event":
            subject, preview, location, organizer_name = fetch_calendar_source(raw_conn, base_id)
            return subject, preview, None, None, location, organizer_name
        return None, None, None, None, None, None

    def _write_result(
        self,
        enriched_conn: sqlite3.Connection,
        interaction_id: str,
        summary: str | None,
        topics: list[str],
    ) -> None:
        now = utc_now()

        enriched_conn.execute(
            """
            DELETE FROM interaction_attributes
            WHERE interaction_id = ?
              AND source_method = ?
              AND attribute_type IN ('topic', ?)
            """,
            (interaction_id, LLM_ENRICHMENT_SOURCE, PROGRESS_ATTRIBUTE_TYPE),
        )

        if summary:
            enriched_conn.execute(
                "UPDATE interactions SET summary = ? WHERE interaction_id = ?",
                (summary, interaction_id),
            )

        # Insert normalized topic rows
        for topic in topics:
            enriched_conn.execute(
                """
                INSERT INTO interaction_attributes (interaction_id, attribute_type, attribute_value, confidence, source_method, analysis_notes)
                VALUES (?, 'topic', ?, 0.8, ?, ?)
                """,
                (interaction_id, topic, LLM_ENRICHMENT_SOURCE, f"Extracted by LLM at {now}."),
            )

        # Progress marker so reruns skip this interaction
        enriched_conn.execute(
            """
            INSERT INTO interaction_attributes (interaction_id, attribute_type, attribute_value, confidence, source_method, analysis_notes)
            VALUES (?, ?, ?, 1.0, ?, ?)
            """,
            (interaction_id, PROGRESS_ATTRIBUTE_TYPE, now, LLM_ENRICHMENT_SOURCE, "Progress marker for LLM enrichment pass."),
        )

        enriched_conn.commit()


# ---------------------------------------------------------------------------
# Entry point
# ---------------------------------------------------------------------------

def parse_args() -> argparse.Namespace:
    local_app_data = Path(os.environ.get("LOCALAPPDATA", Path.home()))
    base_path = local_app_data / "Summerdawn.ai" / "Evelyn"

    parser = argparse.ArgumentParser(description="Second-pass LLM enrichment for the Evelyn interaction history.")
    parser.add_argument("--raw-db", type=Path, default=base_path / "evelyn.db")
    parser.add_argument("--enriched-db", type=Path, default=base_path / "evelyn.enriched.db")
    parser.add_argument("--model", default=DEFAULT_MODEL)
    parser.add_argument("--limit", type=int, default=None, help="Max interactions to enrich (for testing).")
    parser.add_argument(
        "--type",
        dest="types",
        nargs="+",
        choices=["email_conversation", "linkedin_conversation", "calendar_event"],
        default=None,
        help="Interaction types to process. Defaults to all three.",
    )
    parser.add_argument("--dry-run", action="store_true", help="Print prompts without calling the LLM.")
    parser.add_argument("--workers", type=int, default=DEFAULT_WORKERS, help=f"Parallel LLM workers (default: {DEFAULT_WORKERS}).")
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    enricher = LlmEnricher(
        raw_db_path=args.raw_db,
        enriched_db_path=args.enriched_db,
        model=args.model,
        limit=args.limit,
        interaction_types=args.types,
        dry_run=args.dry_run,
        workers=args.workers,
    )
    enricher.run()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
