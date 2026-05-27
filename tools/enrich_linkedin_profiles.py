#!/usr/bin/env python3

"""LinkdAPI public-profile enrichment for Evelyn contacts.

Reads every linkedin_profile_url identity from the enriched database,
fetches the corresponding public profile from LinkdAPI, and upserts the
result into the public_linkedin_profiles table.

One row is kept per LinkedIn profile URL (the most recent fetch), so reruns
refresh stale data rather than accumulating history.  Profiles that were
already fetched successfully are skipped unless --force is passed.

Usage:
    python tools/enrich_linkedin_profiles.py --api-key <key>
    python tools/enrich_linkedin_profiles.py --api-key <key> --limit 10 --force

Requires:
    LINKDAPI_KEY environment variable  (or pass --api-key explicitly)
    pip install requests
"""

from __future__ import annotations

import argparse
import json
import os
import re
import sqlite3
import sys
import time
from datetime import UTC, datetime
from pathlib import Path

# Ensure UTF-8 output on Windows consoles that default to cp1252.
if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")

try:
    import requests
except ImportError:
    sys.exit("requests is required: pip install requests")


# ---------------------------------------------------------------------------
# Configuration
# ---------------------------------------------------------------------------

LINKDAPI_BASE_URL = "https://linkdapi.com/api/v1"
LINKDAPI_PROFILE_ENDPOINT = f"{LINKDAPI_BASE_URL}/profile/full"

# Starting rate limit for the Testing tier (0-99 credits).  The script
# re-reads the live tier limit from the API after startup and adjusts.
DEFAULT_RATE_LIMIT_PER_MINUTE = 7
RATE_LIMIT_REFRESH_EVERY = 50  # re-read tier info every N requests

RETRY_WAIT_SECONDS = 5
MAX_RETRIES = 3


# ---------------------------------------------------------------------------
# API key helpers
# ---------------------------------------------------------------------------


def _read_key_from_appsettings(base_path: Path) -> str:
    """Return the LinkdAPI key from appsettings.json, or an empty string."""
    appsettings = base_path / "appsettings.json"
    try:
        with appsettings.open(encoding="utf-8") as f:
            data = json.load(f)
        return data.get("LinkdApi", data.get("LinkdAPI", {})).get("ApiKey", "")
    except Exception:
        return ""


# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------


def utc_now() -> str:
    return datetime.now(UTC).replace(microsecond=0).isoformat().replace("+00:00", "Z")


def username_from_profile_url(url: str) -> str | None:
    """Extract the LinkedIn username slug from a profile URL.

    Handles URLs such as:
    - https://www.linkedin.com/in/joshuaashton
    - https://www.linkedin.com/in/joshuaashton/
    - https://linkedin.com/in/joshuaashton
    """
    match = re.search(r"linkedin\.com/in/([^/?#]+)", url.strip(), re.IGNORECASE)
    if not match:
        return None
    return match.group(1).strip("/").strip()


def read_tier_limit(api_key: str) -> int:
    """Return the current per-minute rate limit for the API key's tier."""
    try:
        resp = requests.get(
            f"{LINKDAPI_BASE_URL}/credits/tier/k/",
            headers={"X-AUTHAPI-Key": api_key},
            timeout=10,
        )
        if resp.ok:
            data = resp.json().get("data", {})
            return int(data.get("current_tier", {}).get("limit_per_minute", DEFAULT_RATE_LIMIT_PER_MINUTE))
    except Exception:
        pass
    return DEFAULT_RATE_LIMIT_PER_MINUTE


# ---------------------------------------------------------------------------
# LinkdAPI fetch
# ---------------------------------------------------------------------------


def fetch_profile(username: str, api_key: str) -> tuple[int, dict | None]:
    """Fetch a full profile from LinkdAPI.

    Returns (http_status, response_data_dict_or_None).
    """
    for attempt in range(1, MAX_RETRIES + 1):
        try:
            resp = requests.get(
                LINKDAPI_PROFILE_ENDPOINT,
                params={"username": username},
                headers={"X-AUTHAPI-Key": api_key},
                timeout=30,
            )
            if resp.status_code == 429:
                retry_after = int(resp.headers.get("Retry-After", RETRY_WAIT_SECONDS))
                print(f"  rate-limited, waiting {retry_after}s (attempt {attempt}/{MAX_RETRIES})")
                time.sleep(retry_after)
                continue
            try:
                return resp.status_code, resp.json()
            except Exception:
                return resp.status_code, None
        except requests.RequestException as exc:
            print(f"  request error on attempt {attempt}/{MAX_RETRIES}: {exc}")
            if attempt < MAX_RETRIES:
                time.sleep(RETRY_WAIT_SECONDS)
    return -1, None


# ---------------------------------------------------------------------------
# Row extraction
# ---------------------------------------------------------------------------


def extract_row(profile_url: str, username: str, status: int, payload: dict | None) -> tuple:
    """Build the values tuple for public_linkedin_profiles from the raw response."""
    fetched_at = utc_now()
    raw_json = json.dumps(payload, ensure_ascii=False) if payload is not None else None

    if status != 200 or payload is None:
        return (
            profile_url, username, None, None,
            status, fetched_at,
            None, None, None, None, None, None, None,
            None, raw_json,
        )

    data = payload.get("data") or {}

    geo = data.get("geo") or {}
    industry_obj = data.get("industry") or {}

    # contact_info_json bundles fields useful for the dashboard but without
    # promoted columns of their own.
    contact_info = {
        "firstName": data.get("firstName"),
        "lastName": data.get("lastName"),
        "isCreator": data.get("isCreator"),
        "isPremium": data.get("isPremium"),
        "isInfluencer": data.get("isInfluencer"),
        "isOpenToWork": data.get("isOpenToWork"),
        "isHiring": data.get("isHiring"),
        "profilePictures": data.get("profilePictures"),
        "backgroundImage": data.get("backgroundImage"),
        "currentPositions": data.get("currentPositions"),
        "currentEducation": data.get("currentEducation"),
        "languages": data.get("languages"),
        "geo": geo,
        "industryUrn": industry_obj.get("urn"),
    }

    return (
        profile_url,
        username,
        data.get("id"),
        data.get("urn"),
        status,
        fetched_at,
        data.get("summary"),
        data.get("headline"),
        geo.get("full"),
        industry_obj.get("name"),
        data.get("profilePicture"),
        data.get("followerCount"),
        data.get("connectionsCount"),
        json.dumps(contact_info, ensure_ascii=False),
        raw_json,
    )


# ---------------------------------------------------------------------------
# Database operations
# ---------------------------------------------------------------------------

UPSERT_SQL = """
    INSERT INTO public_linkedin_profiles (
        linkedin_profile_url, username, linkedin_id, linkedin_urn,
        fetch_status, fetched_at_utc,
        summary, headline, location, industry,
        profile_picture_url, follower_count, connections_count,
        contact_info_json, raw_json
    ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
    ON CONFLICT(linkedin_profile_url) DO UPDATE SET
        username             = excluded.username,
        linkedin_id          = excluded.linkedin_id,
        linkedin_urn         = excluded.linkedin_urn,
        fetch_status         = excluded.fetch_status,
        fetched_at_utc       = excluded.fetched_at_utc,
        summary              = excluded.summary,
        headline             = excluded.headline,
        location             = excluded.location,
        industry             = excluded.industry,
        profile_picture_url  = excluded.profile_picture_url,
        follower_count       = excluded.follower_count,
        connections_count    = excluded.connections_count,
        contact_info_json    = excluded.contact_info_json,
        raw_json             = excluded.raw_json
"""


def load_pending_urls(conn: sqlite3.Connection, force: bool) -> list[str]:
    """Return LinkedIn profile URLs that still need fetching."""
    if force:
        rows = conn.execute(
            "SELECT identity_value FROM contact_identities WHERE identity_type = 'linkedin_profile_url'"
        ).fetchall()
    else:
        rows = conn.execute(
            """
            SELECT ci.identity_value
            FROM contact_identities ci
            LEFT JOIN public_linkedin_profiles p ON p.linkedin_profile_url = ci.identity_value
            WHERE ci.identity_type = 'linkedin_profile_url'
              AND (p.linkedin_profile_url IS NULL OR p.fetch_status NOT BETWEEN 200 AND 299)
            """
        ).fetchall()
    return [row[0] for row in rows]


# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------


def parse_args() -> argparse.Namespace:
    local_app_data = Path(os.environ.get("LOCALAPPDATA", Path.home()))
    base_path = local_app_data / "Summerdawn.ai" / "Evelyn"

    # Key resolution order: --api-key flag > LINKDAPI_KEY env var > appsettings.json
    default_key = os.environ.get("LINKDAPI_KEY", "") or _read_key_from_appsettings(base_path)

    parser = argparse.ArgumentParser(description="Enrich contacts with LinkdAPI public LinkedIn profile data.")
    parser.add_argument(
        "--enriched-db",
        type=Path,
        default=base_path / "evelyn.enriched.db",
        help="Path to the enriched SQLite database.",
    )
    parser.add_argument(
        "--api-key",
        default=default_key,
        help="LinkdAPI key (or set LINKDAPI_KEY env var, or store in appsettings.json).",
    )
    parser.add_argument(
        "--limit",
        type=int,
        default=None,
        help="Maximum number of profiles to fetch in this run.",
    )
    parser.add_argument(
        "--force",
        action="store_true",
        help="Re-fetch profiles even if already successfully fetched.",
    )
    return parser.parse_args()


def main() -> int:
    args = parse_args()

    if not args.api_key:
        sys.exit("API key required: pass --api-key or set LINKDAPI_KEY env var.")

    if not args.enriched_db.exists():
        sys.exit(f"Enriched DB not found: {args.enriched_db}")

    print(f"enriched_db={args.enriched_db}")
    print("Reading tier rate limit from LinkdAPI...")
    rate_limit_per_minute = read_tier_limit(args.api_key)
    # Stay slightly under the limit to absorb clock skew.
    requests_per_minute = max(1, int(rate_limit_per_minute * 0.9))
    sleep_between = 60.0 / requests_per_minute
    print(f"tier_limit_per_minute={rate_limit_per_minute}, effective_rpm={requests_per_minute}, sleep_s={sleep_between:.2f}")

    with sqlite3.connect(args.enriched_db) as conn:
        conn.row_factory = sqlite3.Row
        pending = load_pending_urls(conn, args.force)

    if args.limit:
        pending = pending[: args.limit]

    print(f"profiles_pending={len(pending)}")
    if not pending:
        print("Nothing to do.")
        return 0

    stats = {"fetched_ok": 0, "fetched_err": 0, "skipped_no_username": 0}

    with sqlite3.connect(args.enriched_db) as conn:
        for i, profile_url in enumerate(pending, start=1):
            username = username_from_profile_url(profile_url)
            if not username:
                print(f"[{i}/{len(pending)}] SKIP  no username in URL: {profile_url}")
                stats["skipped_no_username"] += 1
                continue

            print(f"[{i}/{len(pending)}] FETCH {username}", end="", flush=True)

            # Refresh rate limit periodically as credits are consumed.
            if i % RATE_LIMIT_REFRESH_EVERY == 0:
                rate_limit_per_minute = read_tier_limit(args.api_key)
                requests_per_minute = max(1, int(rate_limit_per_minute * 0.9))
                sleep_between = 60.0 / requests_per_minute
                print(f" [tier refreshed: {rate_limit_per_minute} rpm]", end="", flush=True)

            status, payload = fetch_profile(username, args.api_key)
            row = extract_row(profile_url, username, status, payload)
            conn.execute(UPSERT_SQL, row)
            conn.commit()

            if status == 200:
                stats["fetched_ok"] += 1
                print(f" -> {status} OK")
            else:
                stats["fetched_err"] += 1
                print(f" -> {status} ERROR")

            if i < len(pending):
                time.sleep(sleep_between)

    print()
    for key in sorted(stats):
        print(f"{key}={stats[key]}")
    print(f"profiles_total_attempted={len(pending)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
