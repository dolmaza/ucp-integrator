"""Every table, column and index of part 02, section 2, as SQLAlchemy Core tables.

Types follow D2 rows 3 and 4: TEXT for ids, strings and JSON; INTEGER for amounts (minor
units), times (epoch seconds) and flags; NOT NULL unless a state can lack the value; a
foreign key on each column that names another table's id. Index names follow D2 row 12.
"""

from sqlalchemy import (
    CheckConstraint,
    Column,
    ForeignKey,
    Index,
    Integer,
    MetaData,
    Table,
    Text,
    text,
)

SCHEMA_VERSION = 1  # PRAGMA user_version (D2 row 1)
GENESIS_HASH = "0" * 64  # prev_hash of the first audit row (D2 row 11)

metadata = MetaData()


def _id() -> Column[str]:
    return Column("id", Text, primary_key=True)


def _text(name: str, *, null: bool = False) -> Column[str]:
    return Column(name, Text, nullable=null)


def _int(name: str, *, null: bool = False, default: int | None = None) -> Column[int]:
    if default is None:
        return Column(name, Integer, nullable=null)
    return Column(name, Integer, nullable=null, server_default=text(str(default)))


def _fk(name: str, target: str, *, null: bool = False) -> Column[str]:
    return Column(name, Text, ForeignKey(target), nullable=null)


cards = Table(
    "cards",
    metadata,
    _id(),
    _text("flitt_order_id"),
    _text("state"),
    _text("rectoken", null=True),
    _text("rectoken_lifetime", null=True),
    _text("masked_card", null=True),
    _text("card_type", null=True),
    _int("simulated", default=0),
    _int("created_at"),
    _int("saved_at", null=True),
    CheckConstraint("state IN ('pending','saved','failed','expired')", name="ck_cards_state"),
    Index("uq_cards_flitt_order_id", "flitt_order_id", unique=True),
    Index("uq_cards_saved", "state", unique=True, sqlite_where=text("state='saved'")),
)

proposals = Table(
    "proposals",
    metadata,
    _id(),
    _text("agent_kid"),
    _text("agent_jwk"),
    _text("kind"),
    _text("limits"),
    _text("note", null=True),
    _text("state"),
    # use_alter: proposals and mandate_sets point at each other.
    Column(
        "mandate_set_id",
        Text,
        ForeignKey("mandate_sets.id", use_alter=True, name="fk_proposals_mandate_set_id"),
        nullable=True,
    ),
    _int("created_at"),
    _int("expires_at"),
    _int("decided_at", null=True),
    CheckConstraint("kind IN ('general','buy_order')", name="ck_proposals_kind"),
    CheckConstraint(
        "state IN ('proposed','confirmed','refused','expired')", name="ck_proposals_state"
    ),
)

mandate_sets = Table(
    "mandate_sets",
    metadata,
    _id(),
    _fk("proposal_id", "proposals.id"),
    _text("kind"),
    _text("agent_kid"),
    _text("agent_jwk"),
    _text("open_checkout"),
    _text("open_checkout_digest"),
    _text("open_payment"),
    _text("open_payment_jwt_digest"),
    _text("currency"),
    _int("budget_max", null=True),
    _int("spent", default=0),
    _int("reserved", default=0),
    _text("state"),
    _int("exp"),
    _int("created_at"),
    CheckConstraint("spent>=0", name="ck_mandate_sets_spent"),
    CheckConstraint("reserved>=0", name="ck_mandate_sets_reserved"),
    CheckConstraint("state IN ('active','revoked')", name="ck_mandate_sets_state"),
    Index("uq_mandate_sets_proposal_id", "proposal_id", unique=True),
    Index("uq_mandate_sets_open_checkout_digest", "open_checkout_digest", unique=True),
    Index("uq_mandate_sets_open_payment_jwt_digest", "open_payment_jwt_digest", unique=True),
)

payment_requests = Table(
    "payment_requests",
    metadata,
    _id(),
    _fk("mandate_set_id", "mandate_sets.id", null=True),
    _text("agent_kid"),
    _text("shop_id", null=True),
    _text("transaction_id", null=True),
    _text("checkout_id", null=True),
    _text("checkout_jwt", null=True),
    _int("amount", null=True),
    _text("currency", null=True),
    _text("closed_payment", null=True),
    _text("closed_digest", null=True),
    _text("state"),
    _text("deny_code", null=True),
    _text("deny_rule", null=True),
    _text("message", null=True),
    _text("broken_limits", null=True),
    _text("approval_mandate", null=True),
    _text("error_receipt", null=True),
    _int("live"),
    _text("idem_key"),
    _text("request_hash"),
    _int("created_at"),
    _int("decided_at", null=True),
    _int("approval_expires_at", null=True),
    CheckConstraint(
        "state IN ('allowed','pending_approval','approved','refused','denied')",
        name="ck_payment_requests_state",
    ),
    CheckConstraint("live IN (0,1)", name="ck_payment_requests_live"),
    Index("uq_payment_requests_agent_idem", "agent_kid", "idem_key", unique=True),
    Index(
        "uq_payment_requests_live_txn",
        "transaction_id",
        unique=True,
        sqlite_where=text("live=1"),
    ),
    Index("ix_payment_requests_mandate_set_id", "mandate_set_id"),
)

payment_tokens = Table(
    "payment_tokens",
    metadata,
    _id(),  # SHA-256 hex of the token string
    _text("token_clear", null=True),  # only while state='issued' (D2 row 8)
    _fk("payment_request_id", "payment_requests.id"),
    _text("shop_id"),
    _text("transaction_id"),
    _int("amount"),
    _text("currency"),
    _fk("card_id", "cards.id"),
    _text("state"),
    _int("issued_at"),
    _int("expires_at"),
    _int("ended_at", null=True),
    _text("end_reason", null=True),
    CheckConstraint("amount>0", name="ck_payment_tokens_amount"),
    CheckConstraint(
        "state IN ('issued','redeemed','released','expired')", name="ck_payment_tokens_state"
    ),
    Index("uq_payment_tokens_payment_request_id", "payment_request_id", unique=True),
    Index("ix_payment_tokens_state_expires_at", "state", "expires_at"),
)

payments = Table(
    "payments",
    metadata,
    _id(),
    _fk("token_id", "payment_tokens.id"),
    _fk("payment_request_id", "payment_requests.id"),
    _fk("mandate_set_id", "mandate_sets.id"),
    _text("shop_id"),
    _text("shop_order_ref"),
    _fk("card_id", "cards.id"),
    _text("flitt_order_id"),
    _int("amount"),
    _text("currency"),
    _text("state"),
    _int("refunded", default=0),
    _text("flitt_payment_id", null=True),
    _text("flitt_order_status", null=True),
    _text("rrn", null=True),
    _text("decline_reason", null=True),
    _text("receipt", null=True),
    _int("simulated", default=0),
    _int("created_at"),
    _int("updated_at"),
    CheckConstraint(
        "state IN ('charging','charged','declined','needs_review','refunded')",
        name="ck_payments_state",
    ),
    CheckConstraint("refunded<=amount", name="ck_payments_refunded"),
    Index("uq_payments_token_id", "token_id", unique=True),
    Index("uq_payments_flitt_order_id", "flitt_order_id", unique=True),
    Index("ix_payments_state", "state"),
)

refunds = Table(
    "refunds",
    metadata,
    _id(),  # also Flitt's reverse_id
    _fk("payment_id", "payments.id"),
    _int("amount"),
    _text("state"),
    _text("record", null=True),
    _int("simulated", default=0),
    _text("shop_id"),
    _text("idem_key"),
    _text("request_hash"),  # D2 row 9
    _int("created_at"),
    CheckConstraint("amount>0", name="ck_refunds_amount"),
    CheckConstraint("state IN ('pending','done','failed','unknown')", name="ck_refunds_state"),
    Index("uq_refunds_shop_idem", "shop_id", "idem_key", unique=True),
    Index(
        "uq_refunds_payment_open",
        "payment_id",
        unique=True,
        sqlite_where=text("state IN ('pending','unknown')"),
    ),
)

flitt_events = Table(
    "flitt_events",
    metadata,
    Column("id", Integer, primary_key=True),
    _int("received_at"),
    _text("order_id", null=True),  # a body without an order id is still stored
    _int("signature_ok"),
    _text("body"),
    _int("handled", default=0),
)

idempotency = Table(
    "idempotency",
    metadata,
    Column("scope", Text, primary_key=True),
    Column("key", Text, primary_key=True),
    _text("request_hash"),
    _int("status_code"),
    _text("response"),
    _int("created_at"),
    CheckConstraint("status_code<500", name="ck_idempotency_status_code"),
)

flags = Table(
    "flags",
    metadata,
    Column("name", Text, primary_key=True),
    _text("value"),
)

audit_log = Table(
    "audit_log",
    metadata,
    Column("seq", Integer, primary_key=True, autoincrement=True),
    _int("at"),
    _text("actor"),
    _text("action"),
    _text("subject", null=True),
    _text("decision", null=True),
    _text("detail"),
    _text("prev_hash"),
    _text("hash"),
    sqlite_autoincrement=True,
)
