import os, sqlite3
from pathlib import Path
db = Path(os.path.expandvars(r"%LOCALAPPDATA%\Summerdawn.ai\Evelyn\evelyn.enriched.db"))
with sqlite3.connect(db) as conn:
    conn.row_factory = sqlite3.Row
    for itype in ["email_conversation","linkedin_conversation","calendar_event"]:
        print(f"=== {itype.upper()} ===")
        q = conn.execute("""
            SELECT i.interaction_id, i.description, i.summary,
                   i.started_at_utc, i.ended_at_utc, i.confidence, i.analysis_notes,
                   GROUP_CONCAT(c.display_name, ', ') AS participants
            FROM interactions i
            LEFT JOIN interaction_contacts ic ON ic.interaction_id = i.interaction_id
            LEFT JOIN contacts c ON c.contact_id = ic.contact_id
            WHERE i.interaction_type = ?
            GROUP BY i.interaction_id
            ORDER BY i.started_at_utc DESC LIMIT 3
        """, (itype,)).fetchall()
        for row in q:
            for k,v in dict(row).items():
                print(f"  {k}: {v}")
            print()
