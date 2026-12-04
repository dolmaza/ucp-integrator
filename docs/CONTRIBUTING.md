# Contributing

## Branches and pull requests

- `main` changes **only through merged pull requests**. Nobody commits or pushes to `main` directly.
- Every change starts from an up-to-date `main` on a branch named by intent:
  `feat/<slug>`, `fix/<slug>`, `chore/<slug>`, `perf/<target>`, `docs/<slug>`.
- Commit at logical checkpoints (a layer landed, a component finished). Every
  checkpoint commit builds; no deliberately red commits.
- A PR says what was built, what was verified (build, tests, lint) and anything
  left undone, with the reason. A PR whose gates are red or whose work is incomplete is
  opened as a **draft** and leads with what is unmet.
- The author never merges their own PR; the reviewer does.

## Commit messages

[Conventional Commits](https://www.conventionalcommits.org/):
`<type>(<scope>): <summary>`, e.g. `feat(checkout): complete pipeline AP2 verification`.
Types: `feat`, `fix`, `perf`, `refactor`, `test`, `docs`, `chore`, `ci`, `build`.
Scopes are feature slices or layers (`connector`, `checkout`, `agents`, `ui`, `scaffold`, `dev-env`).

## Gates (CI runs all of them on every PR)

| Area | Gate |
|---|---|
| Backend | `dotnet build` (warnings are errors, analyzers on) · `dotnet test` (unit, architecture, E2E) |
| Frontend | `npm run typecheck` · `npm run lint` (incl. feature-boundary rules) · `npm run format:check` · `npm test` · `npm run e2e` (desktop + Pixel 7) |
| Images | API and UI Docker images build |

## Decisions

Architecture decisions are recorded as ADRs in [`docs/adr/`](adr/)
(`NNNN-short-title.md`, Status / Decision / Consequences). A change that contradicts
an accepted ADR either amends that ADR in the same PR or adds a superseding one.

## UI work

All UI work goes through the **impeccable** skill. Product context for it lives in
[`frontend/ucp-integrator-ui/PRODUCT.md`](../frontend/ucp-integrator-ui/PRODUCT.md)
(kept beside the app because the tool only discovers it there). `DESIGN.md` is written
from the first built surface.
