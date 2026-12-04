# Graph Report - ucp-integrator  (2026-12-04)

## Corpus Check
- 264 files · ~188,164 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 18 file(s) not represented in the graph (top: (none) 11, .props 2, .cmd 1)

## Summary
- 2493 nodes · 5414 edges · 151 communities (130 shown, 21 thin omitted)
- Extraction: 96% EXTRACTED · 4% INFERRED · 0% AMBIGUOUS · INFERRED: 236 edges (avg confidence: 0.84)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `0cc826e9`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- ADR Decision Process
- Result and Error Types
- CI and Telemetry Pipeline
- UCP Integrator Implementation Plan
- Domain Building Blocks
- Frontend Tooling Config
- Frontend Dev Dependencies
- TS App Compiler Options
- Clean Architecture Layers
- UI App Shell and Router
- TS Node Compiler Options
- UcpIntegrator.Api.EndToEndTests.Infrastructure
- Auth and State Layers
- Solution and Domain Projects
- Endpoint Discovery
- npm Scripts
- httpClient.ts
- GlobalExceptionHandler
- API Project Packages
- Frontend Runtime Dependencies
- API Launch Settings
- ChangePasswordPage.test.tsx
- Observability Imports
- UcpIntegrator.Api.Extensions
- i18n en/ka
- E2E Test Project
- Architecture Test Project
- CQRS and Persistence Patterns
- SecurityExtensions.cs
- Application Test Project
- Integration Test Project
- PresentationExtensions.cs
- Application/Infra Projects
- react
- live-browser.js
- Prettier Config
- Vite Config
- Metrics to Prometheus
- fixtures.ts
- TS Project References
- Mobile Native Builds
- Mock Shop and Truth Principle
- connectSSE
- el
- modern-screenshot.umd.js
- setLiveState
- UcpIntegrator.Application.Abstractions.Identity
- initGlobalBar
- initPageChat
- actOnAgentTarget
- showToast
- .Map
- Task
- CancellationToken
- mountSvelteComponentVariant
- .AddAdminIdentity
- live.md
- captureElementToBlob
- IRefreshTokenStore
- UcpIntegratorDbContext
- Responsive Design
- ChangePasswordPage.tsx
- new-work.md
- SKILL.md
- AppShell.tsx
- createLiveBrowserDomHelpers
- authQueries.ts
- animate.md
- AdminAccountSeeder
- Impeccable Asset Producer
- The Toolkit
- createLiveBrowserSessionState
- onAnnotDown
- RefreshTokenStore.cs
- .CreateSessionClient
- Generate Report
- audit.native.md
- injectVariantsFromSource
- new-work-world.md
- One-Command docker-compose Local Stack
- 20261204183853_InitialAdminIdentity.Designer.cs
- New visual work
- new-work-comp.md
- IEndpointGroup
- microsoft_entityframeworkcore
- RefreshToken
- critique.md
- Scan mode (approach C: auto-extract, then confirm descriptive language)
- ADR-0005: Platform performs payment; pending order first
- Fact
- ApiFactory
- Simplify the Design
- Hardening Dimensions
- Mobile Clients Support (PKCE exchange, device tokens)
- Canonical Contract (Ports)
- forms.ts
- ForcedPasswordChangeTests
- clarify.md
- Generate Combined Critique Report
- Nielsen's 10 Heuristics
- document.md
- Handle `generate`
- onboard.md
- polish.md
- quieter.md
- Cognitive Load Assessment
- Init flow
- Contributing Guide
- .TransformAsync
- IdentityServiceCollectionExtensions.cs
- Common Cognitive Load Violations
- doctor.md
- iOS platform
- Operate mode depth (and Read notes)
- Shape
- syncEditBadgeHitProxies
- /complete Checkout Pipeline
- DatabaseInitializer
- Android platform
- colorize.md
- Persona-Based Design Testing
- Extract Flow
- optimize.md
- ADR-0007: Security model
- UcpIntegrator.Infrastructure.csproj
- HttpClient
- UcpIntegrator.Domain.UnitTests.csproj
- Impeccable Finish Reviewer
- Impeccable Manual Edit Applier
- Impeccable Finish Reviewer
- Impeccable Manual Edit Applier
- live-browser-ignores.js
- main.tsx
- Impeccable Motion Reviewer
- bolder.md
- Onboarding Principles
- Design Onboarding Experiences
- Optimization Strategy
- SessionBody
- Impeccable Documenter
- Adaptation Strategies
- Impeccable Documenter
- 4. Plan three variants: identity first, then mode, then axes
- BootstrapAdminOptions
- LayerDependencyTests.cs
- Scoring the report
- Admin console shell, sign-in and overview (Phase 1)
- CLAUDE.md

## God Nodes (most connected - your core abstractions)
1. `connectSSE()` - 38 edges
2. `setLiveState()` - 34 edges
3. `showToast()` - 33 edges
4. `resumeSession()` - 33 edges
5. `initGlobalBar()` - 30 edges
6. `el()` - 29 edges
7. `UcpIntegrator.Application.Abstractions.Identity` - 29 edges
8. `buildInsertConfigureRow()` - 28 edges
9. `handleKeyDown()` - 28 edges
10. `cleanup()` - 27 edges

## Surprising Connections (you probably didn't know these)
- `Step 2: Act by severity` --references--> `init()`  [INFERRED]
  .claude/skills/impeccable/reference/doctor.md → .claude/skills/impeccable/scripts/live-browser.js
- `What this owns, and what it does not` --references--> `init()`  [INFERRED]
  .claude/skills/impeccable/reference/doctor.md → .claude/skills/impeccable/scripts/live-browser.js
- `Step 2: Reuse the page, then start` --references--> `url()`  [INFERRED]
  .claude/skills/impeccable/reference/generate.md → frontend/ucp-integrator-ui/src/shared/api/httpClient.test.ts
- `Poll loop` --references--> `url()`  [INFERRED]
  .claude/skills/impeccable/reference/live.md → frontend/ucp-integrator-ui/src/shared/api/httpClient.test.ts
- `Principle: Nothing the Store Can't Do` --semantically_similar_to--> `Store Platform as Source of Truth`  [INFERRED] [semantically similar]
  frontend/ucp-integrator-ui/PRODUCT.md → README.md

## Import Cycles
- None detected.

## Hyperedges (group relationships)
- **Swappable Infrastructure Abstractions Implemented by Infrastructure Layer** — docs_backend_architecture_icachestore, docs_backend_architecture_ifilestorage, docs_backend_architecture_ieventbus, docs_backend_architecture_ipushsender, docs_backend_architecture_illmprovider [EXTRACTED 1.00]
- **CI pipeline: backend + frontend gates then image build** — _github_workflows_ci_backend_job, _github_workflows_ci_frontend_job, _github_workflows_ci_images_job [EXTRACTED 1.00]
- **Canonical commerce ports implemented by connectors** — docs_plan_icatalogport, docs_plan_icartport, docs_plan_ifulfillmentport, docs_plan_iorderport, docs_plan_ipaymentport, docs_plan_icustomerport, docs_plan_iordereventsource [EXTRACTED 1.00]
- **/complete checkout verification and payment flow** — docs_plan_complete_pipeline, docs_plan_idempotency_key, docs_plan_ap2_mandate, docs_plan_mandate_scope_mismatch, docs_plan_iorderport, docs_plan_ipaymentport, docs_plan_checkout_session [EXTRACTED 1.00]
- **Identity linking via OAuth + SMS OTP** — docs_plan_oauth_authorization_server, docs_plan_isms_sender, docs_plan_brevo_sms, docs_plan_icustomerport [EXTRACTED 1.00]
- **OTLP telemetry flow: API -> Collector -> Tempo/Prometheus/Loki -> Grafana** — docker_compose_api_service, docker_compose_otel_collector_service, deploy_otel_collector_traces_pipeline, deploy_otel_collector_metrics_pipeline, deploy_otel_collector_logs_pipeline, docker_compose_tempo_service, docker_compose_prometheus_service, docker_compose_loki_service, docker_compose_grafana_service [EXTRACTED 1.00]
- **Admin UI Product Principles** — frontend_ucp_integrator_ui_product_principle_truth_over_reassurance, frontend_ucp_integrator_ui_product_principle_two_depths_one_screen, frontend_ucp_integrator_ui_product_principle_safe_by_default, frontend_ucp_integrator_ui_product_principle_georgian_first_language, frontend_ucp_integrator_ui_product_principle_nothing_store_cant_do [EXTRACTED 1.00]
- **Rotating Refresh Token Flow across Backend, Web and Mobile** — docs_backend_architecture_jwt_refresh_rotation, docs_frontend_architecture_auth_feature, docs_mobile_architecture_single_flight_refresh, docs_mobile_architecture_secure_token_storage [EXTRACTED 1.00]
- **OpenAPI Document as Single Source of the API Contract** — docs_backend_architecture_swagger_ui, docs_frontend_architecture_generated_api_contract, docs_mobile_architecture_generated_api_contract [INFERRED 0.85]

## Communities (151 total, 21 thin omitted)

### Community 0 - "ADR Decision Process"
Cohesion: 0.20
Nodes (14): ADR-0001: Hybrid connector model behind a canonical contract, ADR-0002: Code adapters compiled into the image, ADR-0006: Saved-card human-not-present guardrails, ADR-0009: WooCommerce companion plugin (PHP), ADR-0010: Single-tenant deployment, VPS first; in-app monitoring, Audit Log, C# Code Adapters, ConnectorConfiguration Aggregate (Draft/Tested/Published) (+6 more)

### Community 1 - "Result and Error Types"
Cohesion: 0.07
Nodes (18): ICommandHandler, AuthErrors, ValidatingCommandHandler, ValidatingCommandHandler, Error, ErrorType, Conflict, Failure (+10 more)

### Community 2 - "CI and Telemetry Pipeline"
Cohesion: 0.07
Nodes (34): PR Verification Checklist, CI backend job (dotnet restore/build/test), CI frontend job (typecheck/lint/format/test/e2e), CI images job (build-only, api + ui), Grafana datasource: Loki, Grafana datasource: Tempo (traces-to-logs), logs pipeline -> Loki OTLP, OTLP receiver (gRPC 4317 / HTTP 4318) (+26 more)

### Community 3 - "UCP Integrator Implementation Plan"
Cohesion: 0.16
Nodes (14): Backend Architecture Constitution, Modern C# Code Style, Repository Layout (backend/frontend/mobile/docs), Backend Testing Pyramid (xUnit/Moq/WireMock/Testcontainers), Frontend Architecture Constitution, ESLint Boundary Rules, Feature Public API (index.ts barrel), Mobile-First Responsive Design (+6 more)

### Community 4 - "Domain Building Blocks"
Cohesion: 0.11
Nodes (12): AggregateRoot, DomainEvents, Entity, Id, IDomainEvent, OccurredAt, AggregateRootTests, OtherAggregate (+4 more)

### Community 5 - "Frontend Tooling Config"
Cohesion: 0.10
Nodes (23): name, private, type, version, eslint, eslint-config-prettier, eslint-import-resolver-typescript, @eslint/js (+15 more)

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
Cohesion: 0.18
Nodes (15): App(), Providers(), onSessionLost(), queryClient, sessionLostListeners, changePasswordRoute, overviewRoute, Register (+7 more)

### Community 10 - "TS Node Compiler Options"
Cohesion: 0.11
Nodes (17): compilerOptions, allowImportingTsExtensions, erasableSyntaxOnly, lib, module, moduleDetection, noEmit, noFallthroughCasesInSwitch (+9 more)

### Community 11 - "UcpIntegrator.Api.EndToEndTests.Infrastructure"
Cohesion: 0.26
Nodes (3): UcpIntegrator.Api.EndToEndTests.Infrastructure, UcpIntegrator.Api.EndToEndTests.Auth, UcpIntegrator.Api.EndToEndTests

### Community 12 - "Auth and State Layers"
Cohesion: 0.19
Nodes (11): Auth Flows + OAuth (Google/Facebook), JWT Access + Rotating Refresh Tokens (reuse detection), Auth Feature + Protected Routes, Typed HTTP Client (shared/api), TanStack Query (server state), TanStack Router + Typed URL Search Params, Zod Validation at the Boundary, Zustand (global client state) (+3 more)

### Community 13 - "Solution and Domain Projects"
Cohesion: 0.29
Nodes (3): Microsoft.NET.Sdk, Microsoft.NET.Sdk, docker-compose

### Community 15 - "npm Scripts"
Cohesion: 0.17
Nodes (12): scripts, api:generate, build, dev, e2e, format, format:check, lint (+4 more)

### Community 16 - "httpClient.ts"
Cohesion: 0.17
Nodes (15): byCode, errorMessageKey(), ApiError, isApiError(), problemSchema, apiRequest(), http(), refreshAccessToken() (+7 more)

### Community 17 - "GlobalExceptionHandler"
Cohesion: 0.14
Nodes (4): PresentationExtensions, GlobalExceptionHandler, SecurityHeadersMiddleware, UcpIntegrator.Api.Middleware

### Community 18 - "API Project Packages"
Cohesion: 0.17
Nodes (11): Microsoft.AspNetCore.OpenApi, Microsoft.EntityFrameworkCore.Design, OpenTelemetry.Exporter.OpenTelemetryProtocol, OpenTelemetry.Extensions.Hosting, OpenTelemetry.Instrumentation.AspNetCore, OpenTelemetry.Instrumentation.Http, OpenTelemetry.Instrumentation.Runtime, Serilog.AspNetCore (+3 more)

### Community 19 - "Frontend Runtime Dependencies"
Cohesion: 0.13
Nodes (15): dependencies, @fontsource-variable/noto-sans, @fontsource-variable/noto-sans-georgian, @fontsource-variable/noto-sans-mono, @hookform/resolvers, i18next, lucide-react, react (+7 more)

### Community 20 - "API Launch Settings"
Cohesion: 0.20
Nodes (9): applicationUrl, commandName, environmentVariables, launchBrowser, launchUrl, ASPNETCORE_ENVIRONMENT, profiles, Api (+1 more)

### Community 21 - "ChangePasswordPage.test.tsx"
Cohesion: 0.14
Nodes (17): authKeys, changeUrl, profile(), renderPage(), loginUrl, renderSignIn(), RedirectSearch, healthUrl (+9 more)

### Community 23 - "UcpIntegrator.Api.Extensions"
Cohesion: 0.20
Nodes (4): ResultHttpExtensions, UcpIntegrator.Infrastructure, UcpIntegrator.Application, UcpIntegrator.Api.Extensions

### Community 24 - "i18n en/ka"
Cohesion: 0.22
Nodes (7): i18n, initialLocale(), isLocale(), Locale, supportedLocales, keysOf(), i18next

### Community 25 - "E2E Test Project"
Cohesion: 0.22
Nodes (8): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, Testcontainers.PostgreSql, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk, Microsoft.AspNetCore.Mvc.Testing

### Community 26 - "Architecture Test Project"
Cohesion: 0.25
Nodes (7): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk, NetArchTest.Rules

### Community 27 - "CQRS and Persistence Patterns"
Cohesion: 0.29
Nodes (6): BuildingBlocks Shared Kernel, Dapper Read Persistence, EF Core Write Persistence, FluentValidation Pre-Handler Behavior, Repository Pattern + IUnitOfWork, Serilog Structured Logging

### Community 28 - "SecurityExtensions.cs"
Cohesion: 0.14
Nodes (7): AuthorizationPolicies, AuthRateLimitOptions, PermitLimit, Window, RateLimitPolicies, SecurityExtensions, UcpIntegrator.Api.Authorization

### Community 29 - "Application Test Project"
Cohesion: 0.22
Nodes (8): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk, Microsoft.Extensions.DependencyInjection, Moq

### Community 30 - "Integration Test Project"
Cohesion: 0.25
Nodes (7): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, Testcontainers.PostgreSql, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk

### Community 32 - "Application/Infra Projects"
Cohesion: 0.40
Nodes (4): Microsoft.NET.Sdk, FluentValidation, FluentValidation.DependencyInjectionExtensions, Microsoft.Extensions.Logging.Abstractions

### Community 33 - "react"
Cohesion: 0.15
Nodes (16): Stamp(), StampProps, StampTone, tones, fetchGatewayHealthy(), overviewKeys, useGatewayHealth(), GatewayStatus() (+8 more)

### Community 34 - "live-browser.js"
Cohesion: 0.03
Nodes (116): absolutizeUrls(), addManualContextText(), applyPlaceholderSizingStyles(), bufferToBase64(), buildCollapsible(), buildColorModels(), buildListHtml(), buildPlaceholderResizeHandles() (+108 more)

### Community 35 - "Prettier Config"
Cohesion: 0.40
Nodes (4): printWidth, semi, singleQuote, trailingComma

### Community 36 - "Vite Config"
Cohesion: 0.40
Nodes (3): @tailwindcss/vite, vite, @vitejs/plugin-react

### Community 37 - "Metrics to Prometheus"
Cohesion: 0.50
Nodes (4): Grafana datasource: Prometheus (default), metrics pipeline -> Prometheus remote write, grafana service, prometheus service

### Community 38 - "fixtures.ts"
Cohesion: 0.43
Nodes (5): admin, mockGateway(), session(), signIn(), @playwright/test

### Community 44 - "connectSSE"
Cohesion: 0.06
Nodes (84): abortSvelteComponentInjection(), applyParamDefaults(), applyParamValue(), applySavedParamValues(), applySavedSessionMeta(), buildParamsPanel(), clampVariantIndex(), clearSession() (+76 more)

### Community 45 - "el"
Cohesion: 0.07
Nodes (61): actionLabel(), applyConfigureBarChrome(), bindConfigureCountPillTooltip(), bindConfigureInlineControlHover(), bindConfigureModifierPillHover(), buildConfigureActionControl(), buildConfigureCountControl(), buildConfigureRow() (+53 more)

### Community 46 - "modern-screenshot.umd.js"
Cohesion: 0.09
Nodes (55): ae(), be(), bt(), Ce(), s(), Ct(), de(), dt() (+47 more)

### Community 47 - "setLiveState"
Cohesion: 0.11
Nodes (51): applyLiveBarPreference(), beginNewLiveConfiguration(), cancelEditing(), cancelEditingToPicking(), cancelInsertConfigure(), cleanup(), cleanupAcceptedSession(), clearAnnotations() (+43 more)

### Community 48 - "UcpIntegrator.Application.Abstractions.Identity"
Cohesion: 0.09
Nodes (18): AdminClaims, ChangePasswordCommandValidator, LoginCommandValidator, ValidationFailure, UcpIntegrator.Application.Auth.Commands.ChangePassword, UcpIntegrator.Application.Auth.Commands.Logout, UcpIntegrator.BuildingBlocks.Results, UcpIntegrator.Application.Abstractions.Messaging (+10 more)

### Community 49 - "initGlobalBar"
Cohesion: 0.07
Nodes (47): Start, agentHasWorkInFlight(), agentStatusText(), barPaletteForTheme(), brandMarkSvg(), buildDesignHeader(), buildSteerQueueHint(), cursorForInsertAxis() (+39 more)

### Community 50 - "initPageChat"
Cohesion: 0.09
Nodes (49): applyGlobalBarLabelState(), armPageChatForTyping(), attachSteerFocusDebug(), attachSteerFocusGuard(), buildSteerProcessingDots(), clearSteerAwaitTimer(), clearSteerFocusRecoverTimer(), collapsePageChat() (+41 more)

### Community 51 - "actOnAgentTarget"
Cohesion: 0.11
Nodes (45): actOnAgentTarget(), agentTargetBusyReason(), agentTargetOverlayGone(), agentTargetTaken(), claimAgentTarget(), claimAndActOnAgentTarget(), clearStoredManualApplyState(), declineAgentTargetBusy() (+37 more)

### Community 52 - "showToast"
Cohesion: 0.09
Nodes (36): abandonForeignSession(), abandonSupersededGo(), applyEditing(), buildLocatorForLeaf(), buildPickedAnchorSnapshot(), clearMountErrorCard(), copyEditContainerContext(), copyEditLeafContext() (+28 more)

### Community 53 - ".Map"
Cohesion: 0.10
Nodes (12): AuthEndpoints, AuthSessionResponse, ChangePasswordRequest, LoginRequest, RefreshTokenCookie, AdminRoles, All, IQueryHandler (+4 more)

### Community 54 - "Task"
Cohesion: 0.17
Nodes (6): Redeemed, RefreshTokenRedemption, Rejected, Reused, RefreshTokenStore, RefreshTokenStoreTests

### Community 55 - "CancellationToken"
Cohesion: 0.17
Nodes (6): AdminAccount, IssuedToken, ChangePasswordCommand, RefreshSessionCommand, ChangePasswordCommandHandlerTests, RefreshSessionCommandHandlerTests

### Community 56 - "mountSvelteComponentVariant"
Cohesion: 0.10
Nodes (30): acceptedDomAlreadyClean(), applyOriginalAttrsToSvelteAnchor(), clearHandledWrapperReloadStamp(), commitAcceptedSvelteComponentToDom(), commitAcceptedVariantToDom(), componentModuleCandidates(), cyclingCounterText(), cyclingShownVariant() (+22 more)

### Community 57 - ".AddAdminIdentity"
Cohesion: 0.08
Nodes (15): IAccessTokenIssuer, ICurrentUser, Id, CurrentUser, Id, IdentityServiceCollectionExtensions, JwtAccessTokenIssuer, JwtOptions (+7 more)

### Community 58 - "live.md"
Cohesion: 0.07
Nodes (26): Step 1: Parse the request, Step 2: Reuse the page, then start, Step 3: Generate, Step 4: Accept and close, Cleanup, Exit, First-time setup, Handle `accept` (+18 more)

### Community 59 - "captureElementToBlob"
Cohesion: 0.09
Nodes (27): averageRgb01(), captureAndEmit(), captureChromeNodes(), captureElementFromRenderedAncestor(), captureElementToBlob(), checkpointPayload(), compileShader(), cssColorToRgb01() (+19 more)

### Community 60 - "IRefreshTokenStore"
Cohesion: 0.16
Nodes (12): IIdentityService, IRefreshTokenStore, ICommandHandler, ChangePasswordCommandHandler, LoginCommand, LoginCommandHandler, LogoutCommand, LogoutCommandHandler (+4 more)

### Community 61 - "UcpIntegratorDbContext"
Cohesion: 0.09
Nodes (5): IdentityTableNames, UcpIntegratorDbContextModelSnapshot, UcpIntegratorDbContext, RefreshTokens, ManualClock

### Community 62 - "Responsive Design"
Cohesion: 0.08
Nodes (25): Assess Adaptation Challenge, Breakpoints: Content-Driven, Content Adaptation, Desktop Adaptation (Mobile → Desktop), Detect Input Method, Not Just Screen Size, Email Adaptation (Web → Email), Implement Adaptations, Layout Adaptation Patterns (+17 more)

### Community 63 - "ChangePasswordPage.tsx"
Cohesion: 0.18
Nodes (17): Alert(), ButtonProps, Variant, variants, PasswordField(), PasswordFieldProps, TextField(), TextFieldProps (+9 more)

### Community 64 - "new-work.md"
Cohesion: 0.11
Nodes (17): Assess Adaptation Challenge, Implement & Verify, Craft (deprecated alias), Apply, Live-mode signature params, Set the spatial thesis, Two isolated assessments, Verify (+9 more)

### Community 65 - "SKILL.md"
Cohesion: 0.09
Nodes (19): Craft floor, Refuse, Verify, /impeccable foundations, What "done" means, With an id: fix that one item, Without an argument: the roadmap, Constraints (+11 more)

### Community 66 - "AppShell.tsx"
Cohesion: 0.21
Nodes (16): AppShell(), MobileNav(), NavArea, navAreas, NavList(), StatusPage(), StatusPageProps, UserMenu() (+8 more)

### Community 67 - "createLiveBrowserDomHelpers"
Cohesion: 0.13
Nodes (19): createLiveBrowserDomHelpers(), activeElementDeep(), cloneWithoutChrome(), copyTextViaSelection(), cssId(), liveUiRoot(), makeFrozenAnchor(), own() (+11 more)

### Community 68 - "authQueries.ts"
Cohesion: 0.17
Nodes (18): changePassword(), fetchCurrentAdmin(), signIn(), signOut(), currentAdminQuery, useChangePassword(), useSignIn(), useSignOut() (+10 more)

### Community 69 - "animate.md"
Cohesion: 0.09
Nodes (20): Accessibility and control, Choose material by meaning, Find the job, Hover, Implement to the runtime, Set the motion thesis, Timing and easing, Verify (+12 more)

### Community 70 - "AdminAccountSeeder"
Cohesion: 0.17
Nodes (4): AdminUser, MustChangePassword, IdentityService, AdminAccountSeeder

### Community 71 - "Impeccable Asset Producer"
Cohesion: 0.10
Nodes (18): Core Rule, Decision Comps, Impeccable Asset Producer, Input Contract, Output Contract, Review handoff, The job, Act on the receipt (+10 more)

### Community 72 - "The Toolkit"
Cohesion: 0.10
Nodes (20): Animate complex properties, Assess What "Extraordinary" Means Here, For data-heavy interfaces, For functional UI, For performance-critical UI, For visual/marketing surfaces, Implement with Discipline, Interact with the device (+12 more)

### Community 73 - "createLiveBrowserSessionState"
Cohesion: 0.19
Nodes (17): createLiveBrowserSessionState(), clearHandled(), clearScrollY(), clearSession(), isHandled(), loadSession(), markHandled(), nextCheckpointRevision() (+9 more)

### Community 74 - "onAnnotDown"
Cohesion: 0.18
Nodes (19): applyPlaceholderDimensions(), beginEditPin(), buildAnnotationsForCapture(), buildPinElement(), cancelEditingPin(), finalizeEditingPin(), initAnnotOverlay(), localCoords() (+11 more)

### Community 77 - "Generate Report"
Cohesion: 0.12
Nodes (15): 1. Accessibility (A11y), 2. Performance, 3. Theming, 4. Responsive Design, 5. Implementation Integrity (CRITICAL), Audit Health Score, Detailed Findings by Severity, Diagnostic Scan (+7 more)

### Community 78 - "audit.native.md"
Cohesion: 0.12
Nodes (15): 1. Accessibility (VoiceOver / TalkBack), 2. Performance, 3. Appearance & Theming, 4. Platform Conformance (CRITICAL), 5. Adaptivity, Audit Health Score, Detailed Findings by Severity, Diagnostic Scan (+7 more)

### Community 79 - "injectVariantsFromSource"
Cohesion: 0.22
Nodes (16): discardOrphanedSession(), elementMatchesOriginalMarkup(), enterRecoveryWaitingForAnchor(), findLiveElementForOriginalMarkup(), findLiveElementFromAnchorSnapshot(), injectVariantsFromSource(), isCompiledTemplateSourceFile(), isSvelteComponentManifestPath() (+8 more)

### Community 80 - "new-work-world.md"
Cohesion: 0.13
Nodes (11): Comps, Directions, Operate, Comps, Directions, Persuade and Experience, Comps, Directions (+3 more)

### Community 81 - "One-Command docker-compose Local Stack"
Cohesion: 0.14
Nodes (11): Authorization: Roles + Scopes + Resource-based, Containerization & GitHub Actions CI/CD, CORS, Transport & OWASP Hardening, IEventBus / IMessagePublisher (RabbitMQ), One-Command docker-compose Local Stack, OpenTelemetry -> Grafana Stack, Worker Service Project, Frontend as Compose Service (port 5173, VITE_API_URL) (+3 more)

### Community 83 - "New visual work"
Cohesion: 0.14
Nodes (14): 1. Decide what is already true, 2. Ask what will change the work, 3. Choose the right amount of invention, 4. Commit the world, 5. Record the decision, 6. Build with full commitment, 7. Inspect and finish, Both paths (+6 more)

### Community 84 - "new-work-comp.md"
Cohesion: 0.14
Nodes (11): Comp-led: the comp is a measured contract, New visual work: the comp-led build, Containment, Painted material, Region map, What varies independently, After approval: the comp becomes a spec, Generate three compositional options (+3 more)

### Community 85 - "IEndpointGroup"
Cohesion: 0.21
Nodes (3): IEndpointGroup, ProbeEndpoints, UcpIntegrator.Api.Endpoints

### Community 86 - "microsoft_entityframeworkcore"
Cohesion: 0.26
Nodes (3): UcpIntegrator.Infrastructure.Persistence.Configurations, UcpIntegrator.Infrastructure.Identity, UcpIntegrator.Infrastructure.Identity.RefreshTokens

### Community 87 - "RefreshToken"
Cohesion: 0.17
Nodes (10): RefreshToken, ConsumedAt, CreatedAt, ExpiresAt, FamilyId, Id, RevokedAt, TokenHash (+2 more)

### Community 88 - "critique.md"
Cohesion: 0.15
Nodes (12): Action Summary, Ask the User, Assessment A: Design Review, Assessment B: Detector + Browser Evidence, Assessment Orchestration, Deliver the Report, Hard Invariants, Persist the Snapshot (+4 more)

### Community 89 - "Scan mode (approach C: auto-extract, then confirm descriptive language)"
Cohesion: 0.15
Nodes (13): Component translation rules, Narrative mapping, Scan mode (approach C: auto-extract, then confirm descriptive language), Schema, Step 1: Find the design assets, Step 2: Auto-extract what can be auto-extracted, Step 2b: Stage the frontmatter, Step 3: Ask the user for qualitative language (+5 more)

### Community 90 - "ADR-0005: Platform performs payment; pending order first"
Cohesion: 0.27
Nodes (13): ADR-0005: Platform performs payment; pending order first, ADR-0008: Identity linking via hosted OAuth server + SMS OTP, Brevo Transactional SMS Adapter, Cash on Delivery (path c), Hosted Page Payment (path a), ICustomerPort, IPaymentPort, ISmsSender (+5 more)

### Community 92 - "ApiFactory"
Cohesion: 0.17
Nodes (3): ApiFactory, ApiTestGroup, OpenApiExposureTests

### Community 93 - "Simplify the Design"
Cohesion: 0.17
Nodes (11): Assess Current State, Code Simplification, Content Simplification, Document Removed Complexity, Information Architecture, Interaction Simplification, Layout Simplification, Plan Simplification (+3 more)

### Community 94 - "Hardening Dimensions"
Cohesion: 0.17
Nodes (11): Accessibility Resilience, Assess Hardening Needs, Edge Cases & Boundary Conditions, Error Handling, Hardening Dimensions, Input Validation & Sanitization, Internationalization (i18n), Performance Resilience (+3 more)

### Community 96 - "Mobile Clients Support (PKCE exchange, device tokens)"
Cohesion: 0.18
Nodes (11): IPushSender (Expo push service), Mobile Clients Support (PKCE exchange, device tokens), Sign in with Apple Provider, API Compatibility (X-App-Version, update-required screen), Deep Links (baseline, resume after login), Expo Router (thin route files, typed routes), Mobile Feature Slices + Dependency Direction, Push Notifications (Expo push token) (+3 more)

### Community 97 - "Canonical Contract (Ports)"
Cohesion: 0.21
Nodes (10): Canonical Models (CanonicalProduct, CanonicalCart, Money, CanonicalAddress, BuyerIdentity), Version & Capability Negotiation, Fulfillment Fallback Rules, ICatalogPort, IFulfillmentPort, IOrderPort, MCP Transport, UCP Integrator Gateway (+2 more)

### Community 98 - "forms.ts"
Cohesion: 0.29
Nodes (8): changePasswordSchema, ChangePasswordValues, minimumPasswordLength, redirectSearchSchema, signInSchema, SignInValues, @hookform/resolvers, react-hook-form

### Community 100 - "clarify.md"
Cohesion: 0.18
Nodes (10): Actions and navigation, Audit the language, Errors and permissions, Forms, Help and instructional text, Loading, empty, and success states, Rewrite by function, Set the message hierarchy (+2 more)

### Community 101 - "Generate Combined Critique Report"
Cohesion: 0.18
Nodes (11): All Findings, Design Health Score, Design Specificity Verdict, Generate Combined Critique Report, Minor Observations, Overall Impression, Persona Red Flags, Priority Issues (+3 more)

### Community 102 - "Nielsen's 10 Heuristics"
Cohesion: 0.18
Nodes (11): 10. Help and Documentation, 1. Visibility of System Status, 2. Match Between System and Real World, 3. User Control and Freedom, 4. Consistency and Standards, 5. Error Prevention, 6. Recognition Rather Than Recall, 7. Flexibility and Efficiency of Use (+3 more)

### Community 103 - "document.md"
Cohesion: 0.18
Nodes (10): Pitfalls, Seed mode, Step 1: Route through new-work's workshop, Step 2: Write seed DESIGN.md, Step 3: Confirm, Style guidelines, The frontmatter: token schema, The markdown body: eight sections (canonical order) (+2 more)

### Community 104 - "Handle `generate`"
Cohesion: 0.18
Nodes (11): 1. Read the screenshot (if present), 2. Wrap the element, 3. Load the action's reference, 5. Apply the freeform prompt (if present), 6. Deliver variants, 7. Parameters (composition-sized, 0-4 per variant), 8. Signal done, Aborting an in-flight session (+3 more)

### Community 105 - "onboard.md"
Cohesion: 0.18
Nodes (10): Assess Onboarding Needs, Contextual Help, Empty State Design, How to Get Started, Implementation Patterns, Technical approaches:, Verify Onboarding Quality, Visual Interest (+2 more)

### Community 106 - "polish.md"
Cohesion: 0.18
Nodes (10): 1. Establish the system, 2. Gather the evidence, 3. Triage, 4. Polish the whole path, 5. Verify and finish, Color, imagery, and icons, Content and code, Flow and hierarchy (+2 more)

### Community 107 - "quieter.md"
Cohesion: 0.18
Nodes (10): Assess Current State, Color Refinement, Composition Refinement, Motion Reduction, Plan Refinement, Refine the Design, Simplification, Verify Quality (+2 more)

### Community 108 - "Cognitive Load Assessment"
Cohesion: 0.20
Nodes (9): Cognitive Load Assessment, Cognitive Load Checklist, Critique rubric, Extraneous Load: Bad Design, Germane Load: Learning Effort, Heuristics Scoring Guide, Intrinsic Load: The Task Itself, The Working Memory Rule (+1 more)

### Community 109 - "Init flow"
Cohesion: 0.20
Nodes (10): Completion gate, Init flow, Step 1: Load current state, Step 2: Explore the project, Step 3: Interview for product truth, Step 4: Write PRODUCT.md, Step 5: Record workflow defaults, Step 6: Wrap up or resume (+2 more)

### Community 110 - "Contributing Guide"
Cohesion: 0.20
Nodes (9): CI Gates (backend, frontend, images), Contributing Guide, Conventional Commits, Admin Auth (Identity, JWT, roles Admin/Integrator/Viewer), Admin UI (React 19, en/ka), impeccable skill (UI workflow), ucp-integrator-mock-shop, Phased Delivery (Phase 0-11) (+1 more)

### Community 113 - "Common Cognitive Load Violations"
Cohesion: 0.22
Nodes (9): 1. The Wall of Options, 2. The Memory Bridge, 3. The Hidden Navigation, 4. The Jargon Barrier, 5. The Visual Noise Floor, 6. The Inconsistent Pattern, 7. The Multi-Task Demand, 8. The Context Switch (+1 more)

### Community 114 - "doctor.md"
Cohesion: 0.22
Nodes (8): Monorepo notes, Opting out of the boot check, Step 1: Run the pass, Step 2: Act by severity, Step 3: Deprecated fields are binding, Step 4: Do not overclaim on truth drift, Step 5: Compact DESIGN.md only with consent, What this owns, and what it does not

### Community 115 - "iOS platform"
Cohesion: 0.22
Nodes (9): Color & materials, Components & controls, iOS platform, Layout & structure, Motion, The iOS slop test, Touch targets, Typography (+1 more)

### Community 116 - "Operate mode depth (and Read notes)"
Cohesion: 0.22
Nodes (9): Color, Components, Layout, Motion, Operate mode depth (and Read notes), Product constraints, Product permissions, The product slop test (+1 more)

### Community 117 - "Shape"
Cohesion: 0.22
Nodes (8): Cadence, Confirm and stop, Phase 1: Discovery interview, Phase 2: Resolve the design direction, Phase 3: Write the brief, Round 1: purpose, people, and outcome, Round 2: material, behavior, and boundaries, Shape

### Community 118 - "syncEditBadgeHitProxies"
Cohesion: 0.31
Nodes (9): bindEditBadgeProxy(), editBadgeProxyTargets(), initEditBadgeHitProxies(), positionEditBadge(), proxyMouseEvent(), setImportantStyle(), styleEditBadgeProxy(), syncEditBadgeHitProxies() (+1 more)

### Community 119 - "/complete Checkout Pipeline"
Cohesion: 0.42
Nodes (9): ADR-0003: Platform is source of truth; thin session, ADR-0004: AP2 mandate verification and cart re-validation on /complete, AP2 v0.2 Mandate, CheckoutSession (thin session record), /complete Checkout Pipeline, ICartPort, Idempotency-Key handling (Redis), mandate_scope_mismatch error (+1 more)

### Community 120 - "DatabaseInitializer"
Cohesion: 0.29
Nodes (4): DependencyInjection, DatabaseInitializer, DatabaseOptions, MigrateOnStartup

### Community 121 - "Android platform"
Cohesion: 0.25
Nodes (8): Android platform, Color & theming, Components & motion, Layout & structure, The Android slop test, Touch targets, Typography, Verifying the build

### Community 122 - "colorize.md"
Cohesion: 0.25
Nodes (7): Apply at system scale, Audit before choosing, Choose a strategy, Contrast and perception, Live-mode signature params, Verify, Visitor mode

### Community 123 - "Persona-Based Design Testing"
Cohesion: 0.25
Nodes (8): 1. Impatient Power User: "Alex", 2. Confused First-Timer: "Jordan", 3. Accessibility-Dependent User: "Sam", 4. Deliberate Stress Tester: "Riley", 5. Distracted Mobile User: "Casey", Persona-Based Design Testing, Project-Specific Personas, Selecting Personas

### Community 124 - "Extract Flow"
Cohesion: 0.25
Nodes (7): Extract Flow, Step 1: Discover the Design System, Step 2: Identify Patterns, Step 3: Plan Extraction, Step 4: Extract & Enrich, Step 5: Migrate, Step 6: Document

### Community 125 - "optimize.md"
Cohesion: 0.25
Nodes (7): Assess Performance Issues, Core Web Vitals Optimization, Cumulative Layout Shift (CLS < 0.1), Interaction to Next Paint (INP < 200ms), Largest Contentful Paint (LCP < 2.5s), Performance Monitoring, Verify Improvements

### Community 126 - "ADR-0007: Security model"
Cohesion: 0.32
Nodes (8): ADR-0007: Security model, Agent Registry, IKeyVault, IOrderEventSource, Signed Order Webhooks via Outbox + RabbitMQ, PII Field Encryption, Masking and Retention, RFC 9421 Agent Signature Authentication, Worker Service

### Community 127 - "UcpIntegrator.Infrastructure.csproj"
Cohesion: 0.29
Nodes (6): Microsoft.NET.Sdk, EFCore.NamingConventions, Microsoft.AspNetCore.Authentication.JwtBearer, Microsoft.AspNetCore.Identity.EntityFrameworkCore, Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore, Npgsql.EntityFrameworkCore.PostgreSQL

### Community 129 - "UcpIntegrator.Domain.UnitTests.csproj"
Cohesion: 0.29
Nodes (6): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk

### Community 130 - "Impeccable Finish Reviewer"
Cohesion: 0.29
Nodes (6): Checks, in order, Disposition, Impeccable Finish Reviewer, Input Contract, Output Contract, Verdict Pass

### Community 131 - "Impeccable Manual Edit Applier"
Cohesion: 0.29
Nodes (6): Checks, Entry Atomicity, Impeccable Manual Edit Applier, Input Contract, Output Contract, Workflow

### Community 132 - "Impeccable Finish Reviewer"
Cohesion: 0.29
Nodes (6): Checks, in order, Disposition, Impeccable Finish Reviewer, Input Contract, Output Contract, Verdict Pass

### Community 133 - "Impeccable Manual Edit Applier"
Cohesion: 0.29
Nodes (6): Checks, Entry Atomicity, Impeccable Manual Edit Applier, Input Contract, Output Contract, Workflow

### Community 134 - "live-browser-ignores.js"
Cohesion: 0.52
Nodes (6): globToRegex(), matchesScope(), normalizeIgnoreRule(), normalizeIgnoreValue(), pageCandidates(), resolveDetectIgnores()

### Community 135 - "main.tsx"
Cohesion: 0.29
Nodes (5): root, @fontsource-variable/noto-sans, @fontsource-variable/noto-sans-georgian, @fontsource-variable/noto-sans-mono, react-dom

### Community 136 - "Impeccable Motion Reviewer"
Cohesion: 0.33
Nodes (5): Checks, in order, Impeccable Motion Reviewer, Input Contract, Output Contract, Verdict Pass

### Community 137 - "bolder.md"
Cohesion: 0.33
Nodes (5): Before you finish, Scope is sovereign, The amplification, The skeleton test, Why it reads flat

### Community 138 - "Onboarding Principles"
Cohesion: 0.33
Nodes (6): Context Over Ceremony, Make It Optional (When Possible), Onboarding Principles, Respect User Intelligence, Show, Don't Tell, Time to Value

### Community 139 - "Design Onboarding Experiences"
Cohesion: 0.33
Nodes (6): Design Onboarding Experiences, Documentation & Help, Feature Discovery & Adoption, Guided Tours & Walkthroughs, Initial Product Onboarding, Interactive Tutorials

### Community 140 - "Optimization Strategy"
Cohesion: 0.33
Nodes (6): Animation Performance, Loading Performance, Network Optimization, Optimization Strategy, React/Framework Optimization, Rendering Performance

### Community 142 - "Impeccable Documenter"
Cohesion: 0.40
Nodes (4): Impeccable Documenter, Input Contract, Output Contract, Workflow

### Community 143 - "Adaptation Strategies"
Cohesion: 0.40
Nodes (5): Adaptation Strategies, Orientation & foldables, Phone → Tablet (iPad / large screens), Platform → platform (iOS ↔ Android), Web → native (porting a website or web app)

### Community 144 - "Impeccable Documenter"
Cohesion: 0.40
Nodes (4): Impeccable Documenter, Input Contract, Output Contract, Workflow

### Community 145 - "4. Plan three variants: identity first, then mode, then axes"
Cohesion: 0.40
Nodes (5): 4. Plan three variants: identity first, then mode, then axes, Phase A: Extract the identity (non-skippable), Phase B: Pick mode (default vs departure), Phase C: Plan three variants, Phase D: Squint test

### Community 146 - "BootstrapAdminOptions"
Cohesion: 0.50
Nodes (3): BootstrapAdminOptions, Email, Password

### Community 148 - "Scoring the report"
Cohesion: 0.50
Nodes (4): Issue Severity (P0–P3), Reference Material, Score Summary, Scoring the report

## Ambiguous Edges - Review These
- `Admin Roles (Admin, Integrator, Viewer)` → `Frontend Architecture Constitution`  [AMBIGUOUS]
  frontend/ucp-integrator-ui/PRODUCT.md · relation: references

## Knowledge Gaps
- **142 isolated node(s):** `PermitLimit`, `Window`, `Microsoft.AspNetCore.OpenApi`, `Microsoft.EntityFrameworkCore.Design`, `OpenTelemetry.Exporter.OpenTelemetryProtocol` (+137 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 859 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **21 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `/impeccable hooks` connect `SKILL.md` to `.Map`?**
  _High betweenness centrality (0.299) - this node is a cross-community bridge._
- **What connects `PermitLimit`, `Window`, `Microsoft.AspNetCore.OpenApi` to the rest of the system?**
  _142 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `Result and Error Types` be split into smaller, more focused modules?**
  _Cohesion score 0.07195121951219512 - nodes in this community are weakly interconnected._
- **Why does `init()` connect `initGlobalBar` to `live-browser.js`, `createLiveBrowserDomHelpers`, `onAnnotDown`, `connectSSE`, `Init flow`, `setLiveState`, `initPageChat`, `doctor.md`, `actOnAgentTarget`, `live.md`?**
  _High betweenness centrality (0.291) - this node is a cross-community bridge._
- **Should `CI and Telemetry Pipeline` be split into smaller, more focused modules?**
  _Cohesion score 0.06747638326585695 - nodes in this community are weakly interconnected._
- **Why does `IssuedToken` connect `CancellationToken` to `UcpIntegratorDbContext`, `IRefreshTokenStore`, `.Map`, `Task`?**
  _High betweenness centrality (0.194) - this node is a cross-community bridge._

### Low-confidence Hints
_AMBIGUOUS edges — the extractor was unsure. Verify before acting on these._

- **What is the exact relationship between `Admin Roles (Admin, Integrator, Viewer)` and `Frontend Architecture Constitution`?**
  _Edge tagged AMBIGUOUS (relation: references) - confidence is low._