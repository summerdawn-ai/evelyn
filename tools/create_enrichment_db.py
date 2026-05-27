#!/usr/bin/env python3

"""Create the Evelyn enrichment SQLite database schema.

This script owns schema creation for the enrichment database. Run it before
the population and enrichment steps. It never deletes or overwrites an
existing database file.

Usage:
    python tools/create_enrichment_db.py
    python tools/create_enrichment_db.py --enriched-db /path/to/evelyn.enriched.db
"""

from __future__ import annotations

import argparse
import os
import sqlite3
from pathlib import Path


# ---------------------------------------------------------------------------
# Schema
# ---------------------------------------------------------------------------

_SCHEMA_SQL = """
PRAGMA journal_mode = WAL;
PRAGMA foreign_keys = ON;

CREATE TABLE contacts (
    contact_id      TEXT NOT NULL PRIMARY KEY,
    display_name    TEXT NOT NULL,
    given_name      TEXT,
    family_name     TEXT,
    primary_company TEXT,
    primary_title   TEXT,
    category        TEXT,
    strength_score  REAL,
    strength_label  TEXT,
    location_text   TEXT,
    notes           TEXT,
    summary         TEXT,
    analysis_notes  TEXT,
    created_at_utc  TEXT NOT NULL,
    updated_at_utc  TEXT NOT NULL
);

CREATE TABLE contact_identities (
    id             INTEGER PRIMARY KEY AUTOINCREMENT,
    contact_id     TEXT    NOT NULL REFERENCES contacts(contact_id) ON DELETE CASCADE,
    identity_type  TEXT    NOT NULL,
    identity_value TEXT    NOT NULL,
    source_system  TEXT,
    is_primary     INTEGER NOT NULL DEFAULT 0,
    confidence     REAL,
    analysis_notes TEXT,
    UNIQUE(identity_type, identity_value)
);

CREATE TABLE contact_attributes (
    id                    INTEGER PRIMARY KEY AUTOINCREMENT,
    contact_id            TEXT NOT NULL REFERENCES contacts(contact_id) ON DELETE CASCADE,
    attribute_type        TEXT NOT NULL,
    attribute_value       TEXT NOT NULL,
    attribute_status      TEXT NOT NULL,
    confidence            REAL,
    source_summary        TEXT,
    source_interaction_id TEXT,
    valid_from_utc        TEXT,
    valid_to_utc          TEXT,
    analysis_notes        TEXT
);

CREATE TABLE interactions (
    interaction_id     TEXT NOT NULL PRIMARY KEY,
    interaction_type   TEXT NOT NULL,
    description        TEXT,
    summary            TEXT,
    started_at_utc     TEXT,
    ended_at_utc       TEXT,
    location_text      TEXT,
    source_system      TEXT NOT NULL,
    source_entity_type TEXT NOT NULL,
    source_entity_id   TEXT NOT NULL,
    confidence         REAL,
    analysis_notes     TEXT,
    created_at_utc     TEXT NOT NULL
);

CREATE TABLE interaction_contacts (
    interaction_id TEXT NOT NULL REFERENCES interactions(interaction_id) ON DELETE CASCADE,
    contact_id     TEXT NOT NULL REFERENCES contacts(contact_id)         ON DELETE CASCADE,
    role           TEXT,
    confidence     REAL,
    evidence       TEXT,
    PRIMARY KEY (interaction_id, contact_id)
);

CREATE TABLE source_processing (
    source_system              TEXT NOT NULL,
    source_entity_type         TEXT NOT NULL,
    source_entity_id           TEXT NOT NULL,
    source_title               TEXT,
    status                     TEXT NOT NULL,
    processed_at_utc           TEXT NOT NULL,
    matched_contact_ids_json   TEXT,
    reason                     TEXT,
    PRIMARY KEY (source_system, source_entity_type, source_entity_id)
);

-- Public LinkedIn profile data fetched from LinkdAPI.
-- One row per connection URL; re-runs upsert in place so only the latest
-- fetch is retained.  The raw_json and contact_info_json columns carry the
-- full API response and a dashboard-friendly projection respectively.
CREATE TABLE public_linkedin_profiles (
    linkedin_profile_url TEXT    NOT NULL PRIMARY KEY,
    username             TEXT,
    linkedin_id          INTEGER,
    linkedin_urn         TEXT,
    fetch_status         INTEGER,
    fetched_at_utc       TEXT    NOT NULL,
    summary              TEXT,
    headline             TEXT,
    location             TEXT,
    industry             TEXT,
    profile_picture_url  TEXT,
    follower_count       INTEGER,
    connections_count    INTEGER,
    raw_json             TEXT
);

CREATE INDEX idx_contacts_category         ON contacts(category);
CREATE INDEX idx_contacts_strength_score   ON contacts(strength_score DESC);
CREATE INDEX idx_contact_identities_lookup ON contact_identities(identity_type, identity_value);
CREATE INDEX idx_contact_attributes_lookup ON contact_attributes(attribute_type, attribute_value);
CREATE INDEX idx_interactions_started_at   ON interactions(started_at_utc DESC);
CREATE INDEX idx_interaction_contacts_contact_id ON interaction_contacts(contact_id);
CREATE INDEX idx_source_processing_status  ON source_processing(status, source_entity_type);
"""


def initialize_schema(conn: sqlite3.Connection) -> None:
    """Create all enrichment tables and indexes on *conn*.

    The caller is responsible for opening the connection to a freshly created
    (or explicitly cleared) database file before calling this function.
    """
    conn.executescript(_SCHEMA_SQL)


# ---------------------------------------------------------------------------
# CLI entry-point
# ---------------------------------------------------------------------------


def parse_args() -> argparse.Namespace:
    local_app_data = Path(os.environ.get("LOCALAPPDATA", Path.home()))
    base_path = local_app_data / "Summerdawn.ai" / "Evelyn"

    parser = argparse.ArgumentParser(
        description="Create the Evelyn enrichment SQLite database schema."
    )
    parser.add_argument(
        "--enriched-db",
        type=Path,
        default=base_path / "evelyn.enriched.db",
        help="Path to the enriched output SQLite database (must not already exist).",
    )
    return parser.parse_args()


def main() -> int:
    args = parse_args()

    args.enriched_db.parent.mkdir(parents=True, exist_ok=True)
    if args.enriched_db.exists():
        raise SystemExit(
            f"Refusing to overwrite existing database: {args.enriched_db}. "
            "Choose a new path or move the existing file first."
        )

    with sqlite3.connect(args.enriched_db) as conn:
        initialize_schema(conn)

    print(f"Created enrichment database: {args.enriched_db}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
