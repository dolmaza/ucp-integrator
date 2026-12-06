"""The one check between the agent's arguments and the merchant: ids must come from this user's earlier results."""

import sqlite3


class FirewallBlock(Exception):
    """A refusal. `code` is stable; `message` is safe to show the agent."""

    def __init__(self, code: str, message: str):
        super().__init__(message)
        self.code, self.message = code, message


class Provenance:
    """Ids the agent may use: only those that came from this user's earlier merchant responses."""

    def __init__(self, db: sqlite3.Connection):
        self._db = db

    def record(self, user_id: str, kind: str, value: str) -> None:
        self._db.execute("INSERT OR IGNORE INTO seen_ids (user_id, kind, value) VALUES (?, ?, ?)", (user_id, kind, value))

    def require(self, user_id: str, kind: str, value: str) -> None:
        if not self._db.execute("SELECT 1 FROM seen_ids WHERE user_id = ? AND kind = ? AND value = ?", (user_id, kind, value)).fetchone():
            raise FirewallBlock("unknown_id", f"{kind} {value!r} did not come from a merchant response in this account.")
