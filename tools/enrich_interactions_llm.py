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


def build_user_prompt(
    interaction_type: str,
    participant_names: list[str],
    started_at: str | None,
    ended_at: str | None,
    description: str | None,
    subject: str | None,
    cal_preview: str | None,
    email_messages: list[dict] | None,
    linkedin_messages: list[str] | None,
    location: str | None,
) -> str:
    parts: list[str] = []
    parts.append(f"Interaction type: {interaction_type.replace('_', ' ')}")
    if participant_names:
        parts.append(f"Participants: {', '.join(participant_names)}")
    parts.append(f"Date range: {format_date_range(started_at, ended_at)}")
    if description:
        parts.append(f"Existing description: {description}")

    if interaction_type == "email_conversation":
        if subject:
            parts.append(f"Subject: {subject}")
        if email_messages:
            parts.append("Messages:")
            for msg in email_messages:
                sender = msg.get("sender_name") or "unknown"
                preview = (msg.get("preview") or "")[:MAX_EMAIL_CHARS_PER_MSG].strip()
                parts.append(f"  - {sender}: {preview}")

    elif interaction_type == "linkedin_conversation":
        if subject:
            parts.append(f"Subject: {subject}")
        if linkedin_messages:
            parts.append("Messages:")
            for msg in linkedin_messages:
                parts.append(f"  - {msg[:MAX_LINKEDIN_CHARS_PER_MSG].strip()}")

    elif interaction_type == "calendar_event":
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
        if r["body_preview"] and r["body_preview"].strip()
    ]
    return subject, messages, total


def fetch_linkedin_source(raw_conn: sqlite3.Connection, source_entity_id: str) -> tuple[str | None, list[str]]:
    """Returns (conversation subject, list of message contents)."""
    rows = raw_conn.execute(
        """
        SELECT subject, conversation_title, content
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
    messages = [r["content"] for r in rows if r["content"] and r["content"].strip()]
    return subject, messages


def fetch_calendar_source(raw_conn: sqlite3.Connection, source_entity_id: str) -> tuple[str | None, str | None, str | None]:
    """Returns (subject, body_preview, location)."""
    row = raw_conn.execute(
        """
        SELECT subject, body_preview, location_display_name
        FROM calendar_events
        WHERE event_id = ?
        """,
        (source_entity_id,),
    ).fetchone()

    if not row:
        return None, None, None
    return row["subject"], row["body_preview"], row["location_display_name"]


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
                subject, cal_preview, email_messages, linkedin_messages, location = self._fetch_source(raw_conn, itype, row)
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
    ) -> tuple[str | None, str | None, list[dict] | None, list[str] | None, str | None]:
        """Returns (subject, cal_preview, email_messages, linkedin_messages, location)."""
        source_id = row["source_entity_id"]
        base_id = source_id.split("#segment")[0]

        if itype == "email_conversation":
            subject, email_messages, _count = fetch_email_source(raw_conn, base_id)
            return subject, None, email_messages, None, None
        elif itype == "linkedin_conversation":
            subject, messages = fetch_linkedin_source(raw_conn, base_id)
            return subject, None, None, messages, None
        elif itype == "calendar_event":
            subject, preview, location = fetch_calendar_source(raw_conn, base_id)
            return subject, preview, None, None, location
        return None, None, None, None, None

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
