#!/usr/bin/env python3

"""Exploratory enrichment pipeline for building a second SQLite database.

This is intentionally a standalone proof-of-concept script rather than product
code. It reads the raw ingest database in LocalAppData and writes a separate
enriched SQLite database beside it.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import sqlite3
import unicodedata
from collections import Counter, defaultdict
from dataclasses import dataclass
from datetime import UTC, datetime
from pathlib import Path
from typing import Iterable


SELF_EMAILS = {
    "me@singularitopian.com",
    "maverick@elemental.ch",
}

SELF_LINKEDIN_URLS = {
    "https://www.linkedin.com/in/singularitopian",
}

SELF_NAME_KEYS = {
    "bjorn",
    "bjorn jarisch",
    "bjoern",
    "bjoern jarisch",
    "bjorn oliver jarisch",
    "bjoern oliver jarisch",
    "singularitopian",
}

NAME_STOPWORDS = {
    "ai",
    "atelier",
    "birthday",
    "brunch",
    "burn",
    "call",
    "coaching",
    "coffee",
    "conversation",
    "dinner",
    "drinks",
    "event",
    "intro",
    "lunch",
    "meeting",
    "party",
    "pride",
    "talk",
    "video",
    "wedding",
    "work",
    "zurich",
    "zuerich",
}

AUTOMATED_ADDRESS_PREFIXES = (
    "no-reply",
    "noreply",
    "do-not-reply",
    "notification",
    "notifications",
    "notify",
    "newsletter",
)

INTEREST_KEYWORDS = {
    "ai": "AI",
    "artificial intelligence": "AI",
    "machine learning": "AI",
    "ml": "AI",
    "azure": "Azure",
    ".net": ".NET",
    "dotnet": ".NET",
    "data science": "Data Science",
    "data engineer": "Data Engineering",
    "data engineering": "Data Engineering",
    "cybersecurity": "Cybersecurity",
    "security": "Security",
    "recruiting": "Recruiting",
    "recruiter": "Recruiting",
    "talent acquisition": "Recruiting",
    "startup": "Startups",
    "startups": "Startups",
    "founder": "Startups",
    "cycling": "Cycling",
    "bike": "Cycling",
    "music": "Music",
    "london": "London",
    "zurich": "Zurich",
}


def utc_now() -> str:
    return datetime.now(UTC).replace(microsecond=0).isoformat().replace("+00:00", "Z")


def sha1_short(value: str) -> str:
    return hashlib.sha1(value.encode("utf-8")).hexdigest()[:16]


def strip_accents(value: str) -> str:
    normalized = unicodedata.normalize("NFKD", value)
    return "".join(ch for ch in normalized if not unicodedata.combining(ch))


def normalize_whitespace(value: str) -> str:
    return re.sub(r"\s+", " ", value).strip()


def normalize_name(value: str | None) -> str:
    if not value:
        return ""

    value = strip_accents(value)
    value = re.sub(r"\([^)]*\)", " ", value)
    value = value.replace("&", " and ")
    value = value.replace("’", "'")
    value = value.casefold()
    tokens = re.findall(r"[a-z0-9']+", value)
    filtered = [token for token in tokens if token not in {"mr", "mrs", "ms", "dr", "prof", "phd", "mba", "msc", "bsc"}]
    return " ".join(filtered)


def name_keys(*values: str | None) -> set[str]:
    keys: set[str] = set()
    for value in values:
        if not value:
            continue

        direct = normalize_name(value)
        if direct:
            keys.add(direct)

        if "," in value:
            parts = [part.strip() for part in value.split(",") if part.strip()]
            if len(parts) == 2:
                reversed_key = normalize_name(f"{parts[1]} {parts[0]}")
                if reversed_key:
                    keys.add(reversed_key)

    return keys


def clean_subject(value: str | None) -> str:
    if not value:
        return ""

    result = value.strip()
    while True:
        updated = re.sub(r"^(re|fw|fwd|aw|wg)\s*:\s*", "", result, flags=re.IGNORECASE)
        if updated == result:
            break
        result = updated.strip()
    return normalize_whitespace(result)


def parse_json_array(value: str | None) -> list:
    if not value:
        return []
    try:
        parsed = json.loads(value)
        return parsed if isinstance(parsed, list) else []
    except json.JSONDecodeError:
        return []


def best_non_empty(*values: str | None) -> str | None:
    cleaned = [normalize_whitespace(v) for v in values if v and normalize_whitespace(v)]
    if not cleaned:
        return None
    return max(cleaned, key=len)


def infer_category(*texts: str | None) -> str | None:
    haystack = normalized_text(" ".join(text for text in texts if text))
    if not haystack:
        return None
    recruiter_terms = ("recruit", "talent acquisition", "headhunt", "staffing", "sourc")
    founder_terms = ("founder", "co founder", "cofounder", "entrepreneur")
    builder_terms = ("engineer", "developer", "architect", "cto", "data scientist", "product owner")
    investor_terms = ("investor", "venture capital", "vc", "board of directors")

    if any(term in haystack for term in recruiter_terms):
        return "recruiter"
    if any(term in haystack for term in founder_terms):
        return "founder"
    if any(term in haystack for term in investor_terms):
        return "investor"
    if any(term in haystack for term in builder_terms):
        return "builder"
    return None


def is_self(address: str | None = None, display_name: str | None = None, profile_url: str | None = None) -> bool:
    if address and address.strip().casefold() in SELF_EMAILS:
        return True
    if profile_url and profile_url.strip().casefold() in SELF_LINKEDIN_URLS:
        return True
    if display_name and normalize_name(display_name) in SELF_NAME_KEYS:
        return True
    return False


def looks_automated(address: str | None, display_name: str | None) -> bool:
    address = (address or "").strip().casefold()
    display_name_key = normalize_name(display_name)
    if address:
        local_part = address.split("@", 1)[0]
        if any(local_part.startswith(prefix) for prefix in AUTOMATED_ADDRESS_PREFIXES):
            return True
    return any(token in display_name_key for token in ("newsletter", "notification", "web form", "webform"))


def summarize_subjects(subjects: Iterable[str]) -> str | None:
    cleaned = [clean_subject(subject) for subject in subjects if clean_subject(subject)]
    if not cleaned:
        return None

    counts = Counter(cleaned)
    best = sorted(counts.items(), key=lambda item: (-item[1], -len(item[0]), item[0]))[0][0]
    return best


def normalized_text(value: str | None) -> str:
    if not value:
        return ""
    value = strip_accents(value).casefold()
    value = re.sub(r"[^a-z0-9\s\.\-]", " ", value)
    return normalize_whitespace(value)


def parse_utcish(value: str | None) -> datetime | None:
    if not value:
        return None
    try:
        parsed = datetime.fromisoformat(value.replace("Z", "+00:00"))
    except ValueError:
        return None
    if parsed.tzinfo is None:
        return parsed.replace(tzinfo=UTC)
    return parsed.astimezone(UTC)


def pluralize(count: int, singular: str, plural: str | None = None) -> str:
    chosen_plural = plural or f"{singular}s"
    return singular if count == 1 else chosen_plural


def describe_day_span(started_at_utc: str | None, ended_at_utc: str | None) -> str:
    started = parse_utcish(started_at_utc)
    ended = parse_utcish(ended_at_utc)
    if started is None:
        return "unknown duration"
    if ended is None or ended < started:
        ended = started

    day_count = (ended.date() - started.date()).days + 1
    return f"{day_count} {pluralize(day_count, 'day')}"


@dataclass
class MatchResult:
    contact_id: str
    confidence: float
    evidence: str
    derived_identity: tuple[str, str, str, float, str] | None = None


class EnrichmentBuilder:
    def __init__(self, raw_db_path: Path, enriched_db_path: Path) -> None:
        self.raw_db_path = raw_db_path
        self.enriched_db_path = enriched_db_path
        self.now = utc_now()
        self.contacts: dict[str, dict] = {}
        self.identity_index: dict[tuple[str, str], str] = {}
        self.name_index: defaultdict[str, set[str]] = defaultdict(set)
        self.full_name_index: dict[str, str] = {}
        self.first_name_index: dict[str, str] = {}
        self.contact_interactions: defaultdict[str, list[dict]] = defaultdict(list)
        self.source_processing_rows: list[tuple] = []
        self.interactions_rows: list[tuple] = []
        self.interaction_contacts_rows: list[tuple] = []
        self.stats = Counter()

    def run(self) -> None:
        self.initialize_database()

        with sqlite3.connect(self.raw_db_path) as raw_conn:
            raw_conn.row_factory = sqlite3.Row
            self.load_contacts(raw_conn)
            self.load_linkedin_connections(raw_conn)
            self.rebuild_matching_indexes()
            self.insert_contacts()
            self.process_linkedin_conversations(raw_conn)
            self.process_email_conversations(raw_conn)
            self.process_calendar_events(raw_conn)

        self.enrich_contacts()
        self.persist_contact_updates()
        self.persist_interactions()
        self.persist_source_processing()

    def initialize_database(self) -> None:
        self.enriched_db_path.parent.mkdir(parents=True, exist_ok=True)
        if self.enriched_db_path.exists():
            self.enriched_db_path.unlink()

        with sqlite3.connect(self.enriched_db_path) as conn:
            conn.executescript(
                """
                PRAGMA journal_mode = WAL;
                PRAGMA foreign_keys = ON;

                CREATE TABLE contacts (
                    contact_id TEXT NOT NULL PRIMARY KEY,
                    display_name TEXT NOT NULL,
                    given_name TEXT,
                    family_name TEXT,
                    primary_company TEXT,
                    primary_title TEXT,
                    category TEXT,
                    strength_score REAL,
                    strength_label TEXT,
                    location_text TEXT,
                    summary TEXT,
                    analysis_notes TEXT,
                    created_at_utc TEXT NOT NULL,
                    updated_at_utc TEXT NOT NULL
                );

                CREATE TABLE contact_identities (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    contact_id TEXT NOT NULL REFERENCES contacts(contact_id) ON DELETE CASCADE,
                    identity_type TEXT NOT NULL,
                    identity_value TEXT NOT NULL,
                    source_system TEXT,
                    is_primary INTEGER NOT NULL DEFAULT 0,
                    confidence REAL,
                    analysis_notes TEXT,
                    UNIQUE(identity_type, identity_value)
                );

                CREATE TABLE contact_attributes (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    contact_id TEXT NOT NULL REFERENCES contacts(contact_id) ON DELETE CASCADE,
                    attribute_type TEXT NOT NULL,
                    attribute_value TEXT NOT NULL,
                    attribute_status TEXT NOT NULL,
                    confidence REAL,
                    source_summary TEXT,
                    source_interaction_id TEXT,
                    valid_from_utc TEXT,
                    valid_to_utc TEXT,
                    analysis_notes TEXT
                );

                CREATE TABLE interactions (
                    interaction_id TEXT NOT NULL PRIMARY KEY,
                    interaction_type TEXT NOT NULL,
                    description TEXT,
                    summary TEXT,
                    started_at_utc TEXT,
                    ended_at_utc TEXT,
                    location_text TEXT,
                    source_system TEXT NOT NULL,
                    source_entity_type TEXT NOT NULL,
                    source_entity_id TEXT NOT NULL,
                    confidence REAL,
                    analysis_notes TEXT,
                    created_at_utc TEXT NOT NULL
                );

                CREATE TABLE interaction_contacts (
                    interaction_id TEXT NOT NULL REFERENCES interactions(interaction_id) ON DELETE CASCADE,
                    contact_id TEXT NOT NULL REFERENCES contacts(contact_id) ON DELETE CASCADE,
                    role TEXT,
                    confidence REAL,
                    evidence TEXT,
                    PRIMARY KEY (interaction_id, contact_id)
                );

                CREATE TABLE source_processing (
                    source_system TEXT NOT NULL,
                    source_entity_type TEXT NOT NULL,
                    source_entity_id TEXT NOT NULL,
                    source_title TEXT,
                    status TEXT NOT NULL,
                    processed_at_utc TEXT NOT NULL,
                    matched_contact_ids_json TEXT,
                    reason TEXT,
                    PRIMARY KEY (source_system, source_entity_type, source_entity_id)
                );

                CREATE TABLE public_linkedin_profiles (
                    linkedin_profile_url TEXT NOT NULL PRIMARY KEY,
                    username TEXT,
                    linkedin_id INTEGER,
                    linkedin_urn TEXT,
                    fetch_status INTEGER,
                    fetched_at_utc TEXT NOT NULL,
                    summary TEXT,
                    headline TEXT,
                    location TEXT,
                    industry TEXT,
                    profile_picture_url TEXT,
                    follower_count INTEGER,
                    connections_count INTEGER,
                    contact_info_json TEXT,
                    raw_json TEXT
                );

                CREATE INDEX idx_contacts_category ON contacts(category);
                CREATE INDEX idx_contacts_strength_score ON contacts(strength_score DESC);
                CREATE INDEX idx_contact_identities_lookup ON contact_identities(identity_type, identity_value);
                CREATE INDEX idx_contact_attributes_lookup ON contact_attributes(attribute_type, attribute_value);
                CREATE INDEX idx_interactions_started_at ON interactions(started_at_utc DESC);
                CREATE INDEX idx_interaction_contacts_contact_id ON interaction_contacts(contact_id);
                CREATE INDEX idx_source_processing_status ON source_processing(status, source_entity_type);
                """
            )

    def load_contacts(self, raw_conn: sqlite3.Connection) -> None:
        rows = raw_conn.execute(
            """
            SELECT
                contact_id,
                display_name,
                given_name,
                surname,
                company_name,
                job_title,
                email_addresses_json,
                categories_json
            FROM contacts
            """
        ).fetchall()

        for row in rows:
            display_name = best_non_empty(row["display_name"], f"{row['given_name'] or ''} {row['surname'] or ''}")
            if not display_name:
                self.stats["contacts_skipped_without_name"] += 1
                continue

            contact_id = f"outlook:{row['contact_id']}"
            tags = [normalize_whitespace(tag) for tag in parse_json_array(row["categories_json"]) if normalize_whitespace(tag)]
            category = infer_category(display_name, row["job_title"], row["company_name"], " ".join(tags))
            contact = {
                "contact_id": contact_id,
                "display_name": display_name,
                "given_name": best_non_empty(row["given_name"]),
                "family_name": best_non_empty(row["surname"]),
                "primary_company": best_non_empty(row["company_name"]),
                "primary_title": best_non_empty(row["job_title"]),
                "category": category,
                "strength_score": None,
                "strength_label": None,
                "location_text": None,
                "summary": None,
                "analysis_notes": [f"Seeded from Outlook contact {row['contact_id']}."],
                "created_at_utc": self.now,
                "updated_at_utc": self.now,
                "identities": {},
                "attributes": [],
                "sources": {"outlook"},
            }

            self.add_identity(contact, "outlook_contact_id", row["contact_id"], "outlook", True, 1.0, "Immutable Outlook contact id.")

            for email_entry in parse_json_array(row["email_addresses_json"]):
                address = normalize_whitespace(email_entry.get("address") if isinstance(email_entry, dict) else "")
                if address:
                    self.add_identity(contact, "email_address", address, "outlook", False, 0.95, "Email address from Outlook contact.")

            for tag in tags:
                self.add_attribute(contact, "tag", tag, "stable", 0.9, "Outlook contact category.", None, f"Imported from Outlook categories for {display_name}.")

            self.contacts[contact_id] = contact
            self.stats["contacts_seeded_from_outlook"] += 1

    def load_linkedin_connections(self, raw_conn: sqlite3.Connection) -> None:
        self.rebuild_matching_indexes()
        rows = raw_conn.execute(
            """
            SELECT
                profile_url,
                first_name,
                last_name,
                full_name,
                company,
                position,
                connected_on,
                email_address
            FROM linkedin_connections
            """
        ).fetchall()

        for row in rows:
            full_name = best_non_empty(row["full_name"], f"{row['first_name'] or ''} {row['last_name'] or ''}")
            if not full_name:
                self.stats["linkedin_connections_skipped_without_name"] += 1
                continue

            candidate_ids = set()
            for key in name_keys(full_name, f"{row['first_name'] or ''} {row['last_name'] or ''}"):
                candidate_ids.update(self.name_index.get(key, set()))

            if len(candidate_ids) == 1:
                contact = self.contacts[next(iter(candidate_ids))]
                self.stats["linkedin_connections_merged"] += 1
                contact["analysis_notes"].append(f"Merged LinkedIn connection {row['profile_url']} by unique normalized full-name match on '{full_name}'.")
            else:
                contact_id = f"linkedin:{sha1_short(row['profile_url'])}"
                category = infer_category(full_name, row["position"], row["company"])
                contact = {
                    "contact_id": contact_id,
                    "display_name": full_name,
                    "given_name": best_non_empty(row["first_name"]),
                    "family_name": best_non_empty(row["last_name"]),
                    "primary_company": best_non_empty(row["company"]),
                    "primary_title": best_non_empty(row["position"]),
                    "category": category,
                    "strength_score": None,
                    "strength_label": None,
                    "location_text": None,
                    "summary": None,
                    "analysis_notes": [f"Created from unmatched LinkedIn connection {row['profile_url']}."],
                    "created_at_utc": self.now,
                    "updated_at_utc": self.now,
                    "identities": {},
                    "attributes": [],
                    "sources": {"linkedin"},
                }
                self.contacts[contact_id] = contact
                self.stats["contacts_created_from_linkedin_only"] += 1

            contact["primary_company"] = best_non_empty(contact["primary_company"], row["company"])
            contact["primary_title"] = best_non_empty(contact["primary_title"], row["position"])
            contact["category"] = contact["category"] or infer_category(contact["display_name"], contact["primary_title"], contact["primary_company"])
            contact["sources"].add("linkedin")

            self.add_identity(contact, "linkedin_profile_url", row["profile_url"], "linkedin", True, 1.0, "LinkedIn profile URL from connections export.")

            if row["email_address"]:
                self.add_identity(contact, "email_address", row["email_address"], "linkedin", False, 0.75, "Email address from LinkedIn connections export.")

    def rebuild_matching_indexes(self) -> None:
        self.identity_index.clear()
        self.name_index.clear()
        full_name_candidates: defaultdict[str, set[str]] = defaultdict(set)
        first_name_candidates: defaultdict[str, set[str]] = defaultdict(set)

        for contact_id, contact in self.contacts.items():
            for identity in contact["identities"].values():
                key = self.identity_lookup_key(identity["identity_type"], identity["identity_value"])
                if key:
                    self.identity_index[(identity["identity_type"], key)] = contact_id

            for key in name_keys(contact["display_name"], f"{contact['given_name'] or ''} {contact['family_name'] or ''}"):
                if key:
                    self.name_index[key].add(contact_id)
                    full_name_candidates[key].add(contact_id)
                    first_token = key.split()[0]
                    first_name_candidates[first_token].add(contact_id)

        self.full_name_index = {key: next(iter(ids)) for key, ids in full_name_candidates.items() if len(ids) == 1}
        self.first_name_index = {key: next(iter(ids)) for key, ids in first_name_candidates.items() if len(ids) == 1}

    @staticmethod
    def identity_lookup_key(identity_type: str, value: str | None) -> str | None:
        if not value:
            return None
        text = normalize_whitespace(value)
        if not text:
            return None
        if identity_type in {"email_address", "linkedin_profile_url", "outlook_contact_id"}:
            return text.casefold()
        return text

    def add_identity(
        self,
        contact: dict,
        identity_type: str,
        identity_value: str,
        source_system: str,
        is_primary: bool,
        confidence: float,
        analysis_notes: str,
    ) -> None:
        lookup_key = self.identity_lookup_key(identity_type, identity_value)
        if not lookup_key:
            return

        dict_key = (identity_type, lookup_key)
        existing = contact["identities"].get(dict_key)
        if existing:
            existing["is_primary"] = 1 if existing["is_primary"] or is_primary else 0
            existing["confidence"] = max(existing["confidence"], confidence)
            if analysis_notes and analysis_notes not in existing["analysis_notes"]:
                existing["analysis_notes"] += f" {analysis_notes}"
            return

        contact["identities"][dict_key] = {
            "contact_id": contact["contact_id"],
            "identity_type": identity_type,
            "identity_value": normalize_whitespace(identity_value),
            "source_system": source_system,
            "is_primary": 1 if is_primary else 0,
            "confidence": confidence,
            "analysis_notes": analysis_notes,
        }

    def add_attribute(
        self,
        contact: dict,
        attribute_type: str,
        attribute_value: str,
        attribute_status: str,
        confidence: float,
        source_summary: str,
        source_interaction_id: str | None,
        analysis_notes: str,
    ) -> None:
        attribute_value = normalize_whitespace(attribute_value)
        if not attribute_value:
            return

        existing_keys = {
            (item["attribute_type"], item["attribute_value"].casefold(), item["attribute_status"])
            for item in contact["attributes"]
        }
        key = (attribute_type, attribute_value.casefold(), attribute_status)
        if key in existing_keys:
            return

        contact["attributes"].append(
            {
                "contact_id": contact["contact_id"],
                "attribute_type": attribute_type,
                "attribute_value": attribute_value,
                "attribute_status": attribute_status,
                "confidence": confidence,
                "source_summary": source_summary,
                "source_interaction_id": source_interaction_id,
                "valid_from_utc": None,
                "valid_to_utc": None,
                "analysis_notes": analysis_notes,
            }
        )

    def insert_contacts(self) -> None:
        with sqlite3.connect(self.enriched_db_path) as conn:
            conn.executemany(
                """
                INSERT INTO contacts (
                    contact_id, display_name, given_name, family_name, primary_company, primary_title,
                    category, strength_score, strength_label, location_text, summary, analysis_notes,
                    created_at_utc, updated_at_utc
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                """,
                [
                    (
                        contact["contact_id"],
                        contact["display_name"],
                        contact["given_name"],
                        contact["family_name"],
                        contact["primary_company"],
                        contact["primary_title"],
                        contact["category"],
                        contact["strength_score"],
                        contact["strength_label"],
                        contact["location_text"],
                        contact["summary"],
                        " ".join(contact["analysis_notes"]),
                        contact["created_at_utc"],
                        contact["updated_at_utc"],
                    )
                    for contact in self.contacts.values()
                ],
            )

            identity_rows = [
                (
                    identity["contact_id"],
                    identity["identity_type"],
                    identity["identity_value"],
                    identity["source_system"],
                    identity["is_primary"],
                    identity["confidence"],
                    identity["analysis_notes"],
                )
                for contact in self.contacts.values()
                for identity in contact["identities"].values()
            ]

            conn.executemany(
                """
                INSERT INTO contact_identities (
                    contact_id, identity_type, identity_value, source_system, is_primary, confidence, analysis_notes
                ) VALUES (?, ?, ?, ?, ?, ?, ?)
                """,
                identity_rows,
            )

            attribute_rows = [
                (
                    attribute["contact_id"],
                    attribute["attribute_type"],
                    attribute["attribute_value"],
                    attribute["attribute_status"],
                    attribute["confidence"],
                    attribute["source_summary"],
                    attribute["source_interaction_id"],
                    attribute["valid_from_utc"],
                    attribute["valid_to_utc"],
                    attribute["analysis_notes"],
                )
                for contact in self.contacts.values()
                for attribute in contact["attributes"]
            ]
            if attribute_rows:
                conn.executemany(
                    """
                    INSERT INTO contact_attributes (
                        contact_id, attribute_type, attribute_value, attribute_status, confidence,
                        source_summary, source_interaction_id, valid_from_utc, valid_to_utc, analysis_notes
                    ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                    """,
                    attribute_rows,
                )

    def match_contact(self, address: str | None, display_name: str | None, profile_url: str | None = None) -> MatchResult | None:
        if is_self(address, display_name, profile_url):
            return None

        if profile_url:
            key = self.identity_lookup_key("linkedin_profile_url", profile_url)
            if key and ("linkedin_profile_url", key) in self.identity_index:
                contact_id = self.identity_index[("linkedin_profile_url", key)]
                return MatchResult(contact_id, 1.0, f"Matched LinkedIn profile URL {profile_url}.")

        if address:
            key = self.identity_lookup_key("email_address", address)
            if key and ("email_address", key) in self.identity_index:
                contact_id = self.identity_index[("email_address", key)]
                return MatchResult(contact_id, 0.98, f"Matched email address {address}.")

        if address and looks_automated(address, display_name):
            return None

        for key in name_keys(display_name):
            candidate_ids = self.name_index.get(key)
            if candidate_ids and len(candidate_ids) == 1:
                contact_id = next(iter(candidate_ids))
                derived = None
                if address and not looks_automated(address, display_name):
                    lookup_key = self.identity_lookup_key("email_address", address)
                    if lookup_key and ("email_address", lookup_key) not in self.identity_index:
                        derived = (
                            "email_address",
                            address,
                            "derived",
                            0.7,
                            f"Derived email identity from unique display-name match on '{display_name}'.",
                        )
                return MatchResult(contact_id, 0.75, f"Matched unique normalized name '{display_name}'.", derived)

        return None

    def record_source_processing(
        self,
        source_system: str,
        entity_type: str,
        entity_id: str,
        source_title: str | None,
        status: str,
        matched_contact_ids: list[str],
        reason: str,
    ) -> None:
        self.source_processing_rows.append(
            (
                source_system,
                entity_type,
                entity_id,
                source_title,
                status,
                self.now,
                json.dumps(sorted(matched_contact_ids)),
                reason,
            )
        )

    def register_interaction(
        self,
        interaction_id: str,
        interaction_type: str,
        description: str | None,
        summary: str | None,
        started_at_utc: str | None,
        ended_at_utc: str | None,
        location_text: str | None,
        source_system: str,
        source_entity_type: str,
        source_entity_id: str,
        confidence: float,
        analysis_notes: str,
        participants: list[tuple[str, str, float, str]],
    ) -> None:
        self.interactions_rows.append(
            (
                interaction_id,
                interaction_type,
                description,
                summary,
                started_at_utc,
                ended_at_utc,
                location_text,
                source_system,
                source_entity_type,
                source_entity_id,
                confidence,
                analysis_notes,
                self.now,
            )
        )

        for contact_id, role, part_confidence, evidence in participants:
            self.interaction_contacts_rows.append((interaction_id, contact_id, role, part_confidence, evidence))
            self.contact_interactions[contact_id].append(
                {
                    "interaction_id": interaction_id,
                    "interaction_type": interaction_type,
                    "description": description or "",
                    "summary": summary or "",
                    "started_at_utc": started_at_utc,
                    "confidence": part_confidence,
                }
            )

    def maybe_add_derived_identity(self, contact_id: str, derived_identity: tuple[str, str, str, float, str] | None) -> None:
        if not derived_identity:
            return
        identity_type, identity_value, source_system, confidence, analysis_notes = derived_identity
        contact = self.contacts[contact_id]
        self.add_identity(contact, identity_type, identity_value, source_system, False, confidence, analysis_notes)
        lookup_key = self.identity_lookup_key(identity_type, identity_value)
        if lookup_key:
            self.identity_index[(identity_type, lookup_key)] = contact_id

    def process_linkedin_conversations(self, raw_conn: sqlite3.Connection) -> None:
        rows = raw_conn.execute(
            """
            SELECT
                conversation_id,
                sent_at_utc,
                subject,
                conversation_title,
                from_name,
                to_name,
                sender_profile_url,
                recipient_profile_urls_json
            FROM linkedin_messages
            ORDER BY conversation_id, sent_at_utc
            """
        ).fetchall()

        conversations: defaultdict[str, list[sqlite3.Row]] = defaultdict(list)
        for row in rows:
            conversations[row["conversation_id"]].append(row)

        for conversation_id, messages in conversations.items():
            matched: dict[str, MatchResult] = {}
            external_names: set[str] = set()

            for message in messages:
                sender_match = self.match_contact(None, message["from_name"], message["sender_profile_url"])
                if sender_match:
                    current = matched.get(sender_match.contact_id)
                    if current is None or sender_match.confidence > current.confidence:
                        matched[sender_match.contact_id] = sender_match
                    external_names.add(message["from_name"])

                recipient_urls = parse_json_array(message["recipient_profile_urls_json"])
                if recipient_urls:
                    for recipient_url in recipient_urls:
                        match = self.match_contact(None, message["to_name"], recipient_url)
                        if match:
                            current = matched.get(match.contact_id)
                            if current is None or match.confidence > current.confidence:
                                matched[match.contact_id] = match
                            external_names.add(message["to_name"])
                else:
                    recipient_match = self.match_contact(None, message["to_name"], None)
                    if recipient_match:
                        current = matched.get(recipient_match.contact_id)
                        if current is None or recipient_match.confidence > current.confidence:
                            matched[recipient_match.contact_id] = recipient_match
                        external_names.add(message["to_name"])

            if not matched:
                self.record_source_processing(
                    "linkedin",
                    "linkedin_conversation",
                    conversation_id,
                    summarize_subjects(message["subject"] for message in messages),
                    "discarded",
                    [],
                    "No contact match from LinkedIn profile URLs or names.",
                )
                self.stats["linkedin_conversations_discarded"] += 1
                continue

            names_str = ", ".join(sorted(name for name in external_names if name))
            duration_text = describe_day_span(messages[0]["sent_at_utc"], messages[-1]["sent_at_utc"])
            message_text = f"{len(messages)} {pluralize(len(messages), 'message')}"
            source_title = summarize_subjects([message["conversation_title"] or message["subject"] for message in messages])
            if source_title:
                description = f"LinkedIn conversation '{source_title}' with {names_str} across {duration_text} and {message_text}"
            else:
                description = f"LinkedIn conversation with {names_str} across {duration_text} and {message_text}"
            participants = [
                (match.contact_id, "participant", match.confidence, match.evidence)
                for match in matched.values()
            ]
            interaction_id = f"linkedin:{conversation_id}"
            confidence = min(0.98, max(match.confidence for match in matched.values()))
            analysis_notes = " ".join(match.evidence for match in matched.values())

            self.register_interaction(
                interaction_id,
                "linkedin_conversation",
                description,
                None,
                messages[0]["sent_at_utc"],
                messages[-1]["sent_at_utc"],
                None,
                "linkedin",
                "linkedin_conversation",
                conversation_id,
                confidence,
                analysis_notes,
                participants,
            )

            self.record_source_processing(
                "linkedin",
                "linkedin_conversation",
                conversation_id,
                source_title,
                "created",
                list(matched.keys()),
                analysis_notes,
            )
            self.stats["linkedin_conversations_created"] += 1

    def process_email_conversations(self, raw_conn: sqlite3.Connection) -> None:
        messages = raw_conn.execute(
            """
            SELECT
                message_id,
                conversation_id,
                subject,
                sent_at_utc,
                received_at_utc,
                created_at_utc,
                from_name,
                from_address,
                sender_name,
                sender_address
            FROM email_messages
            ORDER BY conversation_id, COALESCE(sent_at_utc, received_at_utc, created_at_utc)
            """
        ).fetchall()
        participants = raw_conn.execute(
            """
            SELECT
                message_id,
                role,
                display_name,
                address
            FROM email_participants
            ORDER BY message_id, ordinal
            """
        ).fetchall()

        participants_by_message: defaultdict[str, list[sqlite3.Row]] = defaultdict(list)
        for participant in participants:
            participants_by_message[participant["message_id"]].append(participant)

        conversations: defaultdict[str, list[sqlite3.Row]] = defaultdict(list)
        for message in messages:
            conversations[message["conversation_id"]].append(message)

        for conversation_id, convo_messages in conversations.items():
            matched: dict[str, MatchResult] = {}
            external_people_keys: set[str] = set()
            evidence: list[str] = []
            all_external_entries: list[tuple[str | None, str | None]] = []

            for message in convo_messages:
                for participant in participants_by_message.get(message["message_id"], []):
                    address = participant["address"]
                    display_name = participant["display_name"]
                    if is_self(address, display_name, None):
                        continue
                    if not address and not display_name:
                        continue

                    all_external_entries.append((address, display_name))
                    personish = normalize_name(display_name) or (address or "").casefold()
                    if personish:
                        external_people_keys.add(personish)

                    match = self.match_contact(address, display_name)
                    if not match:
                        continue

                    current = matched.get(match.contact_id)
                    if current is None or match.confidence > current.confidence:
                        matched[match.contact_id] = match
                    evidence.append(match.evidence)
                    self.maybe_add_derived_identity(match.contact_id, match.derived_identity)

            subject = summarize_subjects(message["subject"] for message in convo_messages)
            if not matched:
                self.record_source_processing(
                    "microsoft",
                    "email_conversation",
                    conversation_id,
                    subject,
                    "discarded",
                    [],
                    "No matched contacts in email participants.",
                )
                self.stats["email_conversations_discarded_no_match"] += 1
                continue

            if len(external_people_keys) > 5:
                self.record_source_processing(
                    "microsoft",
                    "email_conversation",
                    conversation_id,
                    subject,
                    "discarded",
                    list(matched.keys()),
                    f"Too many external participants ({len(external_people_keys)}) for a high-confidence relationship interaction.",
                )
                self.stats["email_conversations_discarded_too_many_people"] += 1
                continue

            if all(looks_automated(address, display_name) for address, display_name in all_external_entries):
                self.record_source_processing(
                    "microsoft",
                    "email_conversation",
                    conversation_id,
                    subject,
                    "discarded",
                    list(matched.keys()),
                    "Participants look automated or transactional.",
                )
                self.stats["email_conversations_discarded_automated"] += 1
                continue

            started_at = convo_messages[0]["sent_at_utc"] or convo_messages[0]["received_at_utc"] or convo_messages[0]["created_at_utc"]
            ended_at = convo_messages[-1]["sent_at_utc"] or convo_messages[-1]["received_at_utc"] or convo_messages[-1]["created_at_utc"]
            duration_text = describe_day_span(started_at, ended_at)
            message_text = f"{len(convo_messages)} {pluralize(len(convo_messages), 'message')}"
            if subject:
                description = f"Email thread '{subject}' across {duration_text} and {message_text}"
            else:
                description = f"Email conversation across {duration_text} and {message_text}"
            interaction_id = f"email:{conversation_id}"
            confidence = min(0.95, max(match.confidence for match in matched.values()))
            analysis_notes = f"Matched {len(matched)} contact(s) from email participants. " + " ".join(sorted(set(evidence)))

            participants_rows = [
                (match.contact_id, "participant", match.confidence, match.evidence)
                for match in matched.values()
            ]
            self.register_interaction(
                interaction_id,
                "email_conversation",
                description,
                None,
                started_at,
                ended_at,
                None,
                "microsoft",
                "email_conversation",
                conversation_id,
                confidence,
                analysis_notes,
                participants_rows,
            )
            self.record_source_processing(
                "microsoft",
                "email_conversation",
                conversation_id,
                subject,
                "created",
                list(matched.keys()),
                analysis_notes,
            )
            self.stats["email_conversations_created"] += 1

    def match_contacts_from_calendar_subject(self, subject: str | None) -> list[MatchResult]:
        if not subject:
            return []

        subject_text = normalized_text(subject)
        found: dict[str, MatchResult] = {}

        for key, contact_id in self.full_name_index.items():
            if len(key.split()) < 2:
                continue
            if f" {key} " in f" {subject_text} " and key not in SELF_NAME_KEYS:
                found[contact_id] = MatchResult(contact_id, 0.82, f"Calendar subject contains full name '{key}'.")

        patterns = []
        match_with = re.search(r"\bwith\s+(.+)$", subject_text)
        if match_with:
            patterns.append(match_with.group(1))

        for separator in (" + ", " - ", " & "):
            if separator in subject_text:
                patterns.extend(part.strip() for part in subject_text.split(separator) if part.strip())

        for pattern in patterns:
            tokens = [token for token in pattern.split() if token not in NAME_STOPWORDS]
            if not tokens:
                continue

            phrase = " ".join(tokens[:4])
            if phrase in self.full_name_index and phrase not in SELF_NAME_KEYS:
                contact_id = self.full_name_index[phrase]
                found.setdefault(contact_id, MatchResult(contact_id, 0.78, f"Calendar subject parsed full-name phrase '{phrase}'."))
                continue

            first_name = tokens[0]
            if first_name in self.first_name_index and first_name not in SELF_NAME_KEYS and len(first_name) >= 3:
                contact_id = self.first_name_index[first_name]
                found.setdefault(contact_id, MatchResult(contact_id, 0.62, f"Calendar subject parsed unique first name '{first_name}'."))

        return list(found.values())

    def process_calendar_events(self, raw_conn: sqlite3.Connection) -> None:
        events = raw_conn.execute(
            """
            SELECT
                event_id,
                subject,
                organizer_name,
                organizer_address,
                start_at_utc,
                end_at_utc,
                is_all_day,
                is_cancelled,
                location_display_name
            FROM calendar_events
            ORDER BY start_at_utc
            """
        ).fetchall()

        attendees = raw_conn.execute(
            """
            SELECT
                event_id,
                role,
                display_name,
                address
            FROM calendar_attendees
            ORDER BY event_id, ordinal
            """
        ).fetchall()

        attendees_by_event: defaultdict[str, list[sqlite3.Row]] = defaultdict(list)
        for attendee in attendees:
            attendees_by_event[attendee["event_id"]].append(attendee)

        for event in events:
            event_id = event["event_id"]
            subject = event["subject"]
            if event["is_cancelled"]:
                self.record_source_processing(
                    "microsoft",
                    "calendar_event",
                    event_id,
                    subject,
                    "discarded",
                    [],
                    "Calendar event is cancelled.",
                )
                self.stats["calendar_events_discarded_cancelled"] += 1
                continue

            matched: dict[str, MatchResult] = {}
            evidence: list[str] = []

            organizer_match = self.match_contact(event["organizer_address"], event["organizer_name"])
            if organizer_match:
                matched[organizer_match.contact_id] = organizer_match
                evidence.append(organizer_match.evidence)
                self.maybe_add_derived_identity(organizer_match.contact_id, organizer_match.derived_identity)

            for attendee in attendees_by_event.get(event_id, []):
                match = self.match_contact(attendee["address"], attendee["display_name"])
                if not match:
                    continue
                current = matched.get(match.contact_id)
                if current is None or match.confidence > current.confidence:
                    matched[match.contact_id] = match
                evidence.append(match.evidence)
                self.maybe_add_derived_identity(match.contact_id, match.derived_identity)

            if not matched:
                for subject_match in self.match_contacts_from_calendar_subject(subject):
                    matched[subject_match.contact_id] = subject_match
                    evidence.append(subject_match.evidence)

            if not matched:
                self.record_source_processing(
                    "microsoft",
                    "calendar_event",
                    event_id,
                    subject,
                    "discarded",
                    [],
                    "No reliable attendee, organizer, or subject-based contact match.",
                )
                self.stats["calendar_events_discarded_no_match"] += 1
                continue

            description = f"Event '{subject}'" if subject else "Event"
            location = best_non_empty(event["location_display_name"])
            confidence = min(0.95, max(match.confidence for match in matched.values()))
            analysis_notes = " ".join(sorted(set(evidence)))
            participants = [
                (match.contact_id, "participant", match.confidence, match.evidence)
                for match in matched.values()
            ]

            self.register_interaction(
                f"calendar:{event_id}",
                "calendar_event",
                description,
                None,
                event["start_at_utc"],
                event["end_at_utc"],
                location,
                "microsoft",
                "calendar_event",
                event_id,
                confidence,
                analysis_notes,
                participants,
            )
            self.record_source_processing(
                "microsoft",
                "calendar_event",
                event_id,
                subject,
                "created",
                list(matched.keys()),
                analysis_notes,
            )
            self.stats["calendar_events_created"] += 1

    def enrich_contacts(self) -> None:
        for contact in self.contacts.values():
            interactions = self.contact_interactions.get(contact["contact_id"], [])
            interaction_count = len(interactions)
            channels = {interaction["interaction_type"] for interaction in interactions}
            source_count = len(contact["sources"])
            last_interaction = max((item["started_at_utc"] for item in interactions if item["started_at_utc"]), default=None)
            recency_bonus = 0.0
            if last_interaction:
                last_dt = parse_utcish(last_interaction)
                if last_dt is not None:
                    age_days = (datetime.now(UTC) - last_dt).days
                    if age_days <= 90:
                        recency_bonus = 0.2
                    elif age_days <= 365:
                        recency_bonus = 0.1

            score = min(
                1.0,
                (0.15 if source_count >= 2 else 0.0)
                + min(interaction_count, 10) * 0.05
                + min(len(channels), 3) * 0.08
                + recency_bonus,
            )

            if score >= 0.7:
                label = "strong"
            elif score >= 0.35:
                label = "medium"
            else:
                label = "weak"

            contact["strength_score"] = round(score, 3)
            contact["strength_label"] = label
            contact["updated_at_utc"] = self.now

            category = contact["category"] or infer_category(contact["display_name"], contact["primary_title"], contact["primary_company"])
            for attribute in contact["attributes"]:
                if attribute["attribute_type"] == "tag":
                    category = category or infer_category(attribute["attribute_value"])
            contact["category"] = category

            profile_fragments = [
                contact["display_name"] or "",
                contact["primary_title"] or "",
                contact["primary_company"] or "",
            ] + [
                attribute["attribute_value"]
                for attribute in contact["attributes"]
                if attribute["attribute_type"] == "tag"
            ]
            profile_haystack = normalized_text(" ".join(profile_fragments))

            for keyword, interest in INTEREST_KEYWORDS.items():
                keyword_in_profile = keyword in profile_haystack
                keyword_interactions = [
                    interaction
                    for interaction in interactions
                    if keyword in normalized_text(f"{interaction['description']} {interaction['summary']}")
                ]

                keep_interest = keyword_in_profile or len(keyword_interactions) >= 2 or any(
                    interaction["interaction_type"] == "calendar_event"
                    and keyword in normalized_text(interaction["description"])
                    for interaction in keyword_interactions
                )

                if keep_interest:
                    self.add_attribute(
                        contact,
                        "interest",
                        interest,
                        "transient",
                        0.7 if keyword_in_profile else 0.55,
                        "Keyword match across profile fields or repeated interaction titles.",
                        None,
                        f"Derived interest '{interest}' from keyword '{keyword}'.",
                    )

            company = f" at {contact['primary_company']}" if contact["primary_company"] else ""
            title = contact["primary_title"] or "Contact"
            summary_bits = [title + company]
            if interaction_count:
                summary_bits.append(f"{interaction_count} linked interaction(s)")
            if contact["category"]:
                summary_bits.append(f"category={contact['category']}")
            summary_bits.append(f"strength={contact['strength_label']}")
            contact["summary"] = ", ".join(summary_bits)

    def persist_contact_updates(self) -> None:
        with sqlite3.connect(self.enriched_db_path) as conn:
            conn.execute("DELETE FROM contact_identities")
            conn.execute("DELETE FROM contact_attributes")

            conn.executemany(
                """
                UPDATE contacts
                SET primary_company = ?, primary_title = ?, category = ?, strength_score = ?, strength_label = ?,
                    location_text = ?, summary = ?, analysis_notes = ?, updated_at_utc = ?
                WHERE contact_id = ?
                """,
                [
                    (
                        contact["primary_company"],
                        contact["primary_title"],
                        contact["category"],
                        contact["strength_score"],
                        contact["strength_label"],
                        contact["location_text"],
                        contact["summary"],
                        " ".join(contact["analysis_notes"]),
                        contact["updated_at_utc"],
                        contact["contact_id"],
                    )
                    for contact in self.contacts.values()
                ],
            )

            identity_rows = [
                (
                    identity["contact_id"],
                    identity["identity_type"],
                    identity["identity_value"],
                    identity["source_system"],
                    identity["is_primary"],
                    identity["confidence"],
                    identity["analysis_notes"],
                )
                for contact in self.contacts.values()
                for identity in contact["identities"].values()
            ]
            conn.executemany(
                """
                INSERT INTO contact_identities (
                    contact_id, identity_type, identity_value, source_system, is_primary, confidence, analysis_notes
                ) VALUES (?, ?, ?, ?, ?, ?, ?)
                """,
                identity_rows,
            )

            attribute_rows = [
                (
                    attribute["contact_id"],
                    attribute["attribute_type"],
                    attribute["attribute_value"],
                    attribute["attribute_status"],
                    attribute["confidence"],
                    attribute["source_summary"],
                    attribute["source_interaction_id"],
                    attribute["valid_from_utc"],
                    attribute["valid_to_utc"],
                    attribute["analysis_notes"],
                )
                for contact in self.contacts.values()
                for attribute in contact["attributes"]
            ]
            conn.executemany(
                """
                INSERT INTO contact_attributes (
                    contact_id, attribute_type, attribute_value, attribute_status, confidence,
                    source_summary, source_interaction_id, valid_from_utc, valid_to_utc, analysis_notes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                """,
                attribute_rows,
            )

    def persist_interactions(self) -> None:
        with sqlite3.connect(self.enriched_db_path) as conn:
            conn.executemany(
                """
                INSERT INTO interactions (
                    interaction_id, interaction_type, description, summary, started_at_utc, ended_at_utc,
                    location_text, source_system, source_entity_type, source_entity_id, confidence,
                    analysis_notes, created_at_utc
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                """,
                self.interactions_rows,
            )
            conn.executemany(
                """
                INSERT INTO interaction_contacts (
                    interaction_id, contact_id, role, confidence, evidence
                ) VALUES (?, ?, ?, ?, ?)
                """,
                self.interaction_contacts_rows,
            )

    def persist_source_processing(self) -> None:
        with sqlite3.connect(self.enriched_db_path) as conn:
            conn.executemany(
                """
                INSERT INTO source_processing (
                    source_system, source_entity_type, source_entity_id, source_title, status,
                    processed_at_utc, matched_contact_ids_json, reason
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?)
                """,
                self.source_processing_rows,
            )


def parse_args() -> argparse.Namespace:
    local_app_data = Path(os.environ.get("LOCALAPPDATA", Path.home()))
    base_path = local_app_data / "Summerdawn.ai" / "Evelyn"

    parser = argparse.ArgumentParser(description="Build the exploratory enrichment SQLite database.")
    parser.add_argument(
        "--raw-db",
        type=Path,
        default=base_path / "evelyn.db",
        help="Path to the raw ingest SQLite database.",
    )
    parser.add_argument(
        "--enriched-db",
        type=Path,
        default=base_path / "evelyn.enriched.db",
        help="Path to the enriched output SQLite database.",
    )
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    builder = EnrichmentBuilder(args.raw_db, args.enriched_db)
    builder.run()

    print(f"raw_db={args.raw_db}")
    print(f"enriched_db={args.enriched_db}")
    for key in sorted(builder.stats):
        print(f"{key}={builder.stats[key]}")
    print(f"contacts_total={len(builder.contacts)}")
    print(f"interactions_total={len(builder.interactions_rows)}")
    print(f"source_processing_total={len(builder.source_processing_rows)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
