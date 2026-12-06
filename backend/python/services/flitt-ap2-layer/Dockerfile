# Image of the Flitt AP2 layer. Build context: backend/python (the uv workspace root).
#   docker compose build ap2-layer
# The final stage holds only the virtual environment: the service and its templates and
# static files run from the installed wheel, not from a source tree.
# PACKAGE picks the workspace member to install; the default builds the layer's image.
# The mock client's compose block builds this file with PACKAGE=mock-client and its own
# command.

FROM ghcr.io/astral-sh/uv:0.13.13-python3.14-trixie-slim AS builder
ARG PACKAGE=flitt-ap2-layer
ENV UV_COMPILE_BYTECODE=1 UV_LINK_MODE=copy UV_NO_DEV=1 UV_PYTHON_DOWNLOADS=0
WORKDIR /app

# Dependencies first, in their own layer. Every workspace member's pyproject.toml is
# mounted, because uv resolves the whole workspace against the lock file.
RUN --mount=type=cache,target=/root/.cache/uv \
    --mount=type=bind,source=uv.lock,target=uv.lock \
    --mount=type=bind,source=pyproject.toml,target=pyproject.toml \
    --mount=type=bind,source=packages/ap2-mandates/pyproject.toml,target=packages/ap2-mandates/pyproject.toml \
    --mount=type=bind,source=services/flitt-ap2-layer/pyproject.toml,target=services/flitt-ap2-layer/pyproject.toml \
    --mount=type=bind,source=services/mock-client/pyproject.toml,target=services/mock-client/pyproject.toml \
    uv sync --frozen --no-install-workspace --no-editable --package ${PACKAGE}

# Then the workspace members, installed as wheels.
COPY . /app
RUN --mount=type=cache,target=/root/.cache/uv \
    uv sync --locked --no-editable --package ${PACKAGE}

FROM python:3.14-slim-trixie
RUN groupadd --system app && useradd --system --gid app --no-create-home app \
    && mkdir -p /data && chown app /data
COPY --from=builder --chown=app:app /app/.venv /app/.venv
ENV PATH="/app/.venv/bin:$PATH" PYTHONUNBUFFERED=1
WORKDIR /app
USER app
EXPOSE 8090
CMD ["uvicorn", "flitt_ap2_layer.main:app", "--host", "0.0.0.0", "--port", "8090"]
