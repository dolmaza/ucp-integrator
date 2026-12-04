# Graph Report - ucp-integrator  (2026-12-04)

## Corpus Check
- 87 files · ~172,153 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 18 file(s) not represented in the graph (top: (none) 11, .props 2, .cmd 1)

## Summary
- 623 nodes · 842 edges · 44 communities (33 shown, 11 thin omitted)
- Extraction: 93% EXTRACTED · 7% INFERRED · 0% AMBIGUOUS · INFERRED: 57 edges (avg confidence: 0.81)
- Token cost: 248,659 input · 0 output

## Community Hubs (Navigation)
- ADRs and Product Plan
- Result and Error Types
- CI and Telemetry Pipeline
- Backend Constitution Rules
- Domain Building Blocks
- Frontend Tooling Config
- Frontend Dev Dependencies
- TS App Compiler Options
- Clean Architecture Layers
- UI App Shell and Router
- TS Node Compiler Options
- API End-to-End Tests
- Auth and State Layers
- Solution and Domain Projects
- Endpoint Discovery
- npm Scripts
- Liveness Query and HTTP Client
- Global Exception Handler
- API Project Packages
- Frontend Runtime Dependencies
- API Launch Settings
- UI Test Harness (MSW)
- DI Composition Root
- i18n en/ka
- E2E Test Project
- Architecture Test Project
- CQRS and Persistence Patterns
- Service Registration Extensions
- Application Test Project
- Integration Test Project
- API Pipeline Namespaces
- Application/Infra Projects
- Overview Feature UI
- Observability Wiring
- Prettier Config
- Vite Config
- Metrics to Prometheus
- Playwright E2E
- TS Project References
- Mobile Native Builds
- Mock Shop and Truth Principle

## God Nodes (most connected - your core abstractions)
1. `compilerOptions` - 22 edges
2. `compilerOptions` - 16 edges
3. `Canonical Contract (Ports)` - 13 edges
4. `scripts` - 12 edges
5. `UCP Integrator Implementation Plan` - 11 edges
6. `UCP Integrator Gateway` - 11 edges
7. `ADR Decision Process` - 11 edges
8. `UCP Integrator (README)` - 11 edges
9. `AggregateRoot` - 10 edges
10. `ADR-0005: Platform performs payment; pending order first` - 10 edges

## Surprising Connections (you probably didn't know these)
- `Principle: Nothing the Store Can't Do` --semantically_similar_to--> `Store Platform as Source of Truth`  [INFERRED] [semantically similar]
  frontend/ucp-integrator-ui/PRODUCT.md → README.md
- `One Deployment per Store (VPS + docker compose + Caddy)` --conceptually_related_to--> `UCP Integrator (README)`  [INFERRED]
  frontend/ucp-integrator-ui/PRODUCT.md → README.md
- `Admin Roles (Admin, Integrator, Viewer)` --references--> `Frontend Architecture Constitution`  [AMBIGUOUS]
  frontend/ucp-integrator-ui/PRODUCT.md → README.md
- `index.html root mount (/src/main.tsx)` --implements--> `ucp-integrator-ui (React 19 admin UI, en + ka)`  [INFERRED]
  frontend/ucp-integrator-ui/index.html → README.md
- `Admin Roles (Admin, Integrator, Viewer)` --conceptually_related_to--> `ucp-integrator-ui (React 19 admin UI, en + ka)`  [INFERRED]
  frontend/ucp-integrator-ui/PRODUCT.md → README.md

## Import Cycles
- None detected.

## Hyperedges (group relationships)
- **/complete checkout verification and payment flow** — docs_plan_complete_pipeline, docs_plan_idempotency_key, docs_plan_ap2_mandate, docs_plan_mandate_scope_mismatch, docs_plan_iorderport, docs_plan_ipaymentport, docs_plan_checkout_session [EXTRACTED 1.00]
- **Canonical commerce ports implemented by connectors** — docs_plan_icatalogport, docs_plan_icartport, docs_plan_ifulfillmentport, docs_plan_iorderport, docs_plan_ipaymentport, docs_plan_icustomerport, docs_plan_iordereventsource [EXTRACTED 1.00]
- **Identity linking via OAuth + SMS OTP** — docs_plan_oauth_authorization_server, docs_plan_isms_sender, docs_plan_brevo_sms, docs_plan_icustomerport [EXTRACTED 1.00]
- **Rotating Refresh Token Flow across Backend, Web and Mobile** — docs_backend_architecture_jwt_refresh_rotation, docs_frontend_architecture_auth_feature, docs_mobile_architecture_single_flight_refresh, docs_mobile_architecture_secure_token_storage [EXTRACTED 1.00]
- **OpenAPI Document as Single Source of the API Contract** — docs_backend_architecture_swagger_ui, docs_frontend_architecture_generated_api_contract, docs_mobile_architecture_generated_api_contract [INFERRED 0.85]
- **Swappable Infrastructure Abstractions Implemented by Infrastructure Layer** — docs_backend_architecture_icachestore, docs_backend_architecture_ifilestorage, docs_backend_architecture_ieventbus, docs_backend_architecture_ipushsender, docs_backend_architecture_illmprovider [EXTRACTED 1.00]
- **OTLP telemetry flow: API -> Collector -> Tempo/Prometheus/Loki -> Grafana** — docker_compose_api_service, docker_compose_otel_collector_service, deploy_otel_collector_traces_pipeline, deploy_otel_collector_metrics_pipeline, deploy_otel_collector_logs_pipeline, docker_compose_tempo_service, docker_compose_prometheus_service, docker_compose_loki_service, docker_compose_grafana_service [EXTRACTED 1.00]
- **CI pipeline: backend + frontend gates then image build** — _github_workflows_ci_backend_job, _github_workflows_ci_frontend_job, _github_workflows_ci_images_job [EXTRACTED 1.00]
- **Admin UI Product Principles** — frontend_ucp_integrator_ui_product_principle_truth_over_reassurance, frontend_ucp_integrator_ui_product_principle_two_depths_one_screen, frontend_ucp_integrator_ui_product_principle_safe_by_default, frontend_ucp_integrator_ui_product_principle_georgian_first_language, frontend_ucp_integrator_ui_product_principle_nothing_store_cant_do [EXTRACTED 1.00]

## Communities (44 total, 11 thin omitted)

### Community 0 - "ADRs and Product Plan"
Cohesion: 0.06
Nodes (64): ADR-0001: Hybrid connector model behind a canonical contract, ADR-0002: Code adapters compiled into the image, ADR-0003: Platform is source of truth; thin session, ADR-0004: AP2 mandate verification and cart re-validation on /complete, ADR-0005: Platform performs payment; pending order first, ADR-0006: Saved-card human-not-present guardrails, ADR-0007: Security model, ADR-0008: Identity linking via hosted OAuth server + SMS OTP (+56 more)

### Community 1 - "Result and Error Types"
Cohesion: 0.07
Nodes (17): Error, ErrorType, Conflict, Failure, NotFound, Unauthorized, Validation, Result (+9 more)

### Community 2 - "CI and Telemetry Pipeline"
Cohesion: 0.07
Nodes (34): PR Verification Checklist, CI backend job (dotnet restore/build/test), CI frontend job (typecheck/lint/format/test/e2e), CI images job (build-only, api + ui), Grafana datasource: Loki, Grafana datasource: Tempo (traces-to-logs), logs pipeline -> Loki OTLP, OTLP receiver (gRPC 4317 / HTTP 4318) (+26 more)

### Community 3 - "Backend Constitution Rules"
Cohesion: 0.06
Nodes (33): Backend Architecture Constitution, CORS, Transport & OWASP Hardening, Modern C# Code Style, IEventBus / IMessagePublisher (RabbitMQ), IPushSender (Expo push service), One-Command docker-compose Local Stack, Mobile Clients Support (PKCE exchange, device tokens), OpenTelemetry -> Grafana Stack (+25 more)

### Community 4 - "Domain Building Blocks"
Cohesion: 0.11
Nodes (12): AggregateRoot, DomainEvents, Entity, Id, IDomainEvent, OccurredAt, AggregateRootTests, OtherAggregate (+4 more)

### Community 5 - "Frontend Tooling Config"
Cohesion: 0.09
Nodes (26): name, private, type, version, eslint, eslint-config-prettier, eslint-import-resolver-typescript, @eslint/js (+18 more)

### Community 6 - "Frontend Dev Dependencies"
Cohesion: 0.07
Nodes (28): devDependencies, eslint, eslint-config-prettier, eslint-import-resolver-typescript, @eslint/js, eslint-plugin-boundaries, eslint-plugin-import-x, eslint-plugin-jsx-a11y (+20 more)

### Community 7 - "TS App Compiler Options"
Cohesion: 0.08
Nodes (23): compilerOptions, allowImportingTsExtensions, erasableSyntaxOnly, jsx, lib, module, moduleDetection, moduleResolution (+15 more)

### Community 8 - "Clean Architecture Layers"
Cohesion: 0.13
Nodes (15): Application Layer, Domain Layer, ICacheStore (Redis cache-aside), Idempotency-Key on Writes (Redis-backed), IEndpointGroup Endpoint Discovery, IFileStorage (S3-compatible), Infrastructure Layer, NetArchTest Fitness Rules ([GUARD]) (+7 more)

### Community 9 - "UI App Shell and Router"
Cohesion: 0.15
Nodes (13): App(), Providers(), queryClient, overviewRoute, Register, rootRoute, router, @tanstack/react-router (+5 more)

### Community 10 - "TS Node Compiler Options"
Cohesion: 0.11
Nodes (17): compilerOptions, allowImportingTsExtensions, erasableSyntaxOnly, lib, module, moduleDetection, noEmit, noFallthroughCasesInSwitch (+9 more)

### Community 11 - "API End-to-End Tests"
Cohesion: 0.14
Nodes (3): LivenessProbeTests, OpenApiExposureTests, UcpIntegrator.Api.EndToEndTests

### Community 12 - "Auth and State Layers"
Cohesion: 0.14
Nodes (13): Auth Flows + OAuth (Google/Facebook), Authorization: Roles + Scopes + Resource-based, Containerization & GitHub Actions CI/CD, JWT Access + Rotating Refresh Tokens (reuse detection), Auth Feature + Protected Routes, Typed HTTP Client (shared/api), TanStack Query (server state), TanStack Router + Typed URL Search Params (+5 more)

### Community 13 - "Solution and Domain Projects"
Cohesion: 0.15
Nodes (9): Microsoft.NET.Sdk, Microsoft.NET.Sdk, coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk (+1 more)

### Community 14 - "Endpoint Discovery"
Cohesion: 0.17
Nodes (3): IEndpointGroup, EndpointExtensions, UcpIntegrator.Api.Endpoints

### Community 15 - "npm Scripts"
Cohesion: 0.17
Nodes (12): scripts, api:generate, build, dev, e2e, format, format:check, lint (+4 more)

### Community 16 - "Liveness Query and HTTP Client"
Cohesion: 0.24
Nodes (8): fetchLiveness(), overviewKeys, useApiLiveness(), http(), HttpError, env, envSchema, zod

### Community 18 - "API Project Packages"
Cohesion: 0.18
Nodes (10): Microsoft.AspNetCore.OpenApi, OpenTelemetry.Exporter.OpenTelemetryProtocol, OpenTelemetry.Extensions.Hosting, OpenTelemetry.Instrumentation.AspNetCore, OpenTelemetry.Instrumentation.Http, OpenTelemetry.Instrumentation.Runtime, Serilog.AspNetCore, Serilog.Sinks.OpenTelemetry (+2 more)

### Community 19 - "Frontend Runtime Dependencies"
Cohesion: 0.18
Nodes (11): dependencies, @hookform/resolvers, i18next, react, react-dom, react-hook-form, react-i18next, @tanstack/react-query (+3 more)

### Community 20 - "API Launch Settings"
Cohesion: 0.20
Nodes (9): applicationUrl, commandName, environmentVariables, launchBrowser, launchUrl, ASPNETCORE_ENVIRONMENT, profiles, Api (+1 more)

### Community 21 - "UI Test Harness (MSW)"
Cohesion: 0.33
Nodes (6): aliveUrl, renderWithProviders(), server, msw, @testing-library/jest-dom, @testing-library/react

### Community 23 - "DI Composition Root"
Cohesion: 0.25
Nodes (3): DependencyInjection, UcpIntegrator.Infrastructure, UcpIntegrator.Application

### Community 24 - "i18n en/ka"
Cohesion: 0.25
Nodes (5): i18n, supportedLocales, keysOf(), i18next, vitest

### Community 25 - "E2E Test Project"
Cohesion: 0.25
Nodes (7): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk, Microsoft.AspNetCore.Mvc.Testing

### Community 26 - "Architecture Test Project"
Cohesion: 0.25
Nodes (7): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk, NetArchTest.Rules

### Community 27 - "CQRS and Persistence Patterns"
Cohesion: 0.29
Nodes (6): BuildingBlocks Shared Kernel, Dapper Read Persistence, EF Core Write Persistence, FluentValidation Pre-Handler Behavior, Repository Pattern + IUnitOfWork, Serilog Structured Logging

### Community 29 - "Application Test Project"
Cohesion: 0.29
Nodes (6): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk

### Community 30 - "Integration Test Project"
Cohesion: 0.29
Nodes (6): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk

### Community 32 - "Application/Infra Projects"
Cohesion: 0.33
Nodes (4): Microsoft.NET.Sdk, Microsoft.NET.Sdk, FluentValidation, FluentValidation.DependencyInjectionExtensions

### Community 33 - "Overview Feature UI"
Cohesion: 0.60
Nodes (3): ApiStatus(), OverviewPage(), react-i18next

### Community 35 - "Prettier Config"
Cohesion: 0.40
Nodes (4): printWidth, semi, singleQuote, trailingComma

### Community 36 - "Vite Config"
Cohesion: 0.40
Nodes (3): @tailwindcss/vite, vite, @vitejs/plugin-react

### Community 37 - "Metrics to Prometheus"
Cohesion: 0.50
Nodes (4): Grafana datasource: Prometheus (default), metrics pipeline -> Prometheus remote write, grafana service, prometheus service

## Ambiguous Edges - Review These
- `Frontend Architecture Constitution` → `Admin Roles (Admin, Integrator, Viewer)`  [AMBIGUOUS]
  frontend/ucp-integrator-ui/PRODUCT.md · relation: references

## Knowledge Gaps
- **111 isolated node(s):** `Microsoft.AspNetCore.OpenApi`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Instrumentation.AspNetCore`, `OpenTelemetry.Instrumentation.Http` (+106 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 280 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **11 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `devDependencies` connect `Frontend Dev Dependencies` to `Frontend Tooling Config`?**
  _High betweenness centrality (0.018) - this node is a cross-community bridge._
- **What connects `Microsoft.AspNetCore.OpenApi`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `OpenTelemetry.Extensions.Hosting` to the rest of the system?**
  _111 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `ADRs and Product Plan` be split into smaller, more focused modules?**
  _Cohesion score 0.058385093167701865 - nodes in this community are weakly interconnected._
- **Why does `scripts` connect `npm Scripts` to `Frontend Tooling Config`?**
  _High betweenness centrality (0.008) - this node is a cross-community bridge._
- **Should `Result and Error Types` be split into smaller, more focused modules?**
  _Cohesion score 0.06648936170212766 - nodes in this community are weakly interconnected._
- **Why does `dependencies` connect `Frontend Runtime Dependencies` to `Frontend Tooling Config`?**
  _High betweenness centrality (0.007) - this node is a cross-community bridge._

### Low-confidence Hints
_AMBIGUOUS edges — the extractor was unsure. Verify before acting on these._

- **What is the exact relationship between `Frontend Architecture Constitution` and `Admin Roles (Admin, Integrator, Viewer)`?**
  _Edge tagged AMBIGUOUS (relation: references) - confidence is low._