FROM ghcr.io/astral-sh/uv:0.12.5-python3.13-trixie-slim

ENV UV_COMPILE_BYTECODE=1 UV_LINK_MODE=copy UV_PYTHON_DOWNLOADS=never
WORKDIR /app
COPY pyproject.toml uv.lock .python-version ./
RUN uv sync --frozen --no-dev --no-install-project
COPY src ./src
RUN uv sync --frozen --no-dev

RUN useradd --system --uid 10001 --home-dir /data app && install -d -o app /data
USER app
ENV PATH="/app/.venv/bin:$PATH" GATEWAY_HOST=0.0.0.0
EXPOSE 8787
CMD ["gateway"]
