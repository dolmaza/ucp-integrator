"""structlog JSON logging with the request id bound per request [N16k].

Named `log.py`, not `logging.py`, so it never shadows the standard library module.
Tracebacks are rendered as plain text (`format_exc_info`), never with local variables,
so a value held in a local (a token, a key) cannot reach the log.
"""

import logging
import sys
from typing import Any

import structlog

_configured = False


def _stderr_logger(*_args: Any) -> structlog.PrintLogger:
    # Looked up on every call, so a redirected stderr (tests, uvicorn) is honoured.
    return structlog.PrintLogger(file=sys.stderr)


def configure_logging() -> None:
    """Set up structlog once: JSON lines on stderr with level, time and bound context."""
    global _configured
    if _configured:
        return
    structlog.configure(
        processors=[
            structlog.contextvars.merge_contextvars,
            structlog.processors.add_log_level,
            structlog.processors.TimeStamper(fmt="iso", utc=True),
            structlog.processors.format_exc_info,
            structlog.processors.JSONRenderer(),
        ],
        wrapper_class=structlog.make_filtering_bound_logger(logging.INFO),
        logger_factory=_stderr_logger,
        cache_logger_on_first_use=False,
    )
    _configured = True


def get_logger(name: str) -> Any:
    """Return a logger that carries `module=<name>` on every line. It is lazy, so it may
    be created at import time, before `configure_logging` runs."""
    return structlog.get_logger(module=name)


def bind_request_id(request_id: str) -> None:
    """Bind the request id to every log line of the current request."""
    structlog.contextvars.clear_contextvars()
    structlog.contextvars.bind_contextvars(request_id=request_id)


def short_secret(value: str) -> str:
    """The only form in which a token may appear in a log: its first 8 characters [N16i]."""
    return value[:8]
