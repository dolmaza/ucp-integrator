# Graph Report - ucp-integrator  (2026-12-05)

## Corpus Check
- 938 files · ~317,303 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 25 file(s) not represented in the graph (top: (none) 16, .props 4, .cmd 1)

## Summary
- 5381 nodes · 14291 edges · 220 communities (192 shown, 28 thin omitted)
- Extraction: 94% EXTRACTED · 6% INFERRED · 0% AMBIGUOUS · INFERRED: 885 edges (avg confidence: 0.84)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `b3717ac0`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- ADR Decision Process
- .Failure
- CI and Telemetry Pipeline
- UCP Integrator Implementation Plan
- Domain Building Blocks
- package.json
- Frontend Dev Dependencies
- TS App Compiler Options
- Clean Architecture Layers
- EngineHost
- TS Node Compiler Options
- UcpIntegrator.Api.EndToEndTests.Infrastructure
- Auth and State Layers
- Solution and Domain Projects
- UcpIntegrator.Application.Abstractions.Commerce.Models
- CheckoutResponse
- httpClient.ts
- GlobalExceptionHandler
- API Project Packages
- Frontend Runtime Dependencies
- API Launch Settings
- TestPanel.tsx
- Components
- UcpIntegrator.BuildingBlocks.Results
- contract.zod.ts
- E2E Test Project
- Architecture Test Project
- CQRS and Persistence Patterns
- StoreSettings
- Application Test Project
- Integration Test Project
- JsonNode
- Application/Infra Projects
- react
- live-browser.js
- Prettier Config
- Error
- Metrics to Prometheus
- connectorFixtures.ts
- TS Project References
- Mobile Native Builds
- Mock Shop and Truth Principle
- connectSSE
- el
- modern-screenshot.umd.js
- setLiveState
- UcpIntegrator.Application.Abstractions.Identity
- connectorApi.ts
- initPageChat
- actOnAgentTarget
- applyEditing
- UcpOptions
- UcpIntegratorDbContext
- IRefreshTokenStore
- mountSvelteComponentVariant
- MappingEditor.tsx
- live.md
- UcpIntegrator.Domain.Connectors.Definitions
- OperationExecutorTests
- Application/DependencyInjection.cs
- Responsive Design
- jsonDiff
- typeset.md
- SKILL.md
- react-i18next
- createLiveBrowserDomHelpers
- UcpIntegrator.Application.Ucp.Models.Common
- animate.md
- RunTestCommandHandlerTests
- Impeccable Asset Producer
- IReadOnlyList
- createLiveBrowserSessionState
- captureElementToBlob
- microsoft_extensions_options
- .CreateSessionClient
- ConnectorDefinition
- Generate Report
- resumeSession
- new-work-world.md
- One-Command docker-compose Local Stack
- .RunCoreAsync
- New visual work
- system_globalization
- IEndpointGroup
- UcpIntegrator.Application.Abstractions.Security
- StoredTestRun
- critique.md
- Scan mode (approach C: auto-extract, then confirm descriptive language)
- ADR-0005: Platform performs payment; pending order first
- Fact
- ShopStore
- Simplify the Design
- Hardening Dimensions
- Mobile Clients Support (PKCE exchange, device tokens)
- Canonical Contract (Ports)
- UcpIntegrator.MockShop.Store
- ApiFactory
- clarify.md
- Generate Combined Critique Report
- Nielsen's 10 Heuristics
- .CreateDb
- .Complete
- onboard.md
- polish.md
- quieter.md
- Cognitive Load Assessment
- Init flow
- Contributing Guide
- DateTimeOffset
- RefreshTokenStoreTests
- Common Cognitive Load Violations
- ConnectorManifest
- ShippingRuleSet
- Operate mode depth (and Read notes)
- Shape
- .Success
- /complete Checkout Pipeline
- Product
- Android platform
- colorize.md
- Persona-Based Design Testing
- actOnAgentTarget
- optimize.md
- ADR-0007: Security model
- UcpIntegrator.Infrastructure.csproj
- .Bind
- microsoft_entityframeworkcore
- Impeccable Finish Reviewer
- Impeccable Manual Edit Applier
- JsonObject
- Impeccable Manual Edit Applier
- live-browser-ignores.js
- OrderStatus
- Impeccable Motion Reviewer
- OperationContract
- ErrorRule
- ConnectorAuth
- Customer
- OperationFailure
- Impeccable Documenter
- UcpIntegrator.Api.Authorization
- .Check
- ObservabilityExtensions.cs
- ILogger
- DateTimeOffset
- Scoring the report
- Admin console shell, sign-in and overview (Phase 1)
- CLAUDE.md
- UcpIntegrator.MockShop.Carts
- IOptions
- PaymentOutcomeStatus
- VersionRecord
- ShopStore
- IEnumerable
- ProductView
- TestRunRecord
- CheckoutSession
- UcpIntegrator.MockShop.Tests.csproj
- Mapping a store platform
- UcpIntegrator.Api.Endpoints.Connector.Contracts
- .TransformAsync
- FulfillmentDestination
- ShopOptions
- MappingContractCheckerTests
- .Render
- CartEndpoints
- .Map
- UcpIntegrator.BuildingBlocks.Results
- Handle `generate`
- .Assess
- audit.native.md
- /impeccable hooks
- StoredTestRun
- new-work-comp.md
- .For
- CheckoutRequest
- RedisStoreTests
- ConnectorRecord
- ApiFactory
- Connector workspace (Phase 2)
- hasTextRows
- SettingsEndpoints.cs
- .CreateAgentClient
- TimeSpan
- Guid
- prepare.py
- OperationContract
- ConnectorReadService
- .Parse
- ConnectorPersistenceTests
- JwtOptions
- StoreRecord
- UCP in the gateway
- scripts
- .TryParse
- Responsive Design
- i18n.ts
- ConnectorVersionStatus
- CatalogSearchRequest
- .Create
- iOS platform
- IdempotencyClaimOutcome
- Impeccable Finish Reviewer
- main.tsx
- FieldMappingShape
- UcpSchemas
- HostingEnvironment
- bolder.md
- ADR-0011: Hand-written UCP wire models, checked against the vendored schemas
- vite.config.ts
- RulesRecord
- KeyVaultOptions
- Store settings and fulfillment (Phase 3)
- conformance/README.md
- run.sh
- ucp/README.md
- ucpintegration/README.md

## God Nodes (most connected - your core abstractions)
1. `Result` - 171 edges
2. `UcpIntegrator.BuildingBlocks.Results` - 108 edges
3. `ConnectorDefinition` - 68 edges
4. `UcpIntegrator.Domain.Connectors.Definitions` - 66 edges
5. `UcpIntegrator.Application.Abstractions.Commerce.Models` - 59 edges
6. `UcpIntegrator.Application.Ucp.Models.Common` - 52 edges
7. `UcpIntegrator.Application.Abstractions.Messaging` - 49 edges
8. `react-i18next` - 47 edges
9. `CheckoutSession` - 46 edges
10. `CanonicalCart` - 44 edges

## Surprising Connections (you probably didn't know these)
- `Create or replace the visual world` --references--> `pick()`  [INFERRED]
  .claude/skills/impeccable/reference/new-work-world.md → frontend/ucp-integrator-ui/src/features/connector/components/operations/MappingEditor.tsx
- `Line breaks` --references--> `pretty()`  [INFERRED]
  .claude/skills/impeccable/reference/typeset.md → frontend/ucp-integrator-ui/src/features/connector/components/operations/TestPanel.tsx
- `Step 2: Act by severity` --references--> `init()`  [INFERRED]
  .claude/skills/impeccable/reference/doctor.md → .claude/skills/impeccable/scripts/live-browser.js
- `What this owns, and what it does not` --references--> `init()`  [INFERRED]
  .claude/skills/impeccable/reference/doctor.md → .claude/skills/impeccable/scripts/live-browser.js
- `Start` --references--> `init()`  [INFERRED]
  .claude/skills/impeccable/reference/live.md → .claude/skills/impeccable/scripts/live-browser.js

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

## Communities (220 total, 28 thin omitted)

### Community 0 - "ADR Decision Process"
Cohesion: 0.20
Nodes (14): ADR-0001: Hybrid connector model behind a canonical contract, ADR-0002: Code adapters compiled into the image, ADR-0006: Saved-card human-not-present guardrails, ADR-0009: WooCommerce companion plugin (PHP), ADR-0010: Single-tenant deployment, VPS first; in-app monitoring, Audit Log, C# Code Adapters, ConnectorConfiguration Aggregate (Draft/Tested/Published) (+6 more)

### Community 1 - ".Failure"
Cohesion: 0.09
Nodes (28): ICommandHandler, IUnitOfWork, LoginCommand, ValidatingCommandHandler, ValidatingCommandHandler, CreateConnectorCommand, CreateConnectorCommandHandler, DiscardDraftCommand (+20 more)

### Community 2 - "CI and Telemetry Pipeline"
Cohesion: 0.07
Nodes (34): PR Verification Checklist, CI backend job (dotnet restore/build/test), CI frontend job (typecheck/lint/format/test/e2e), CI images job (build-only, api + ui), Grafana datasource: Loki, Grafana datasource: Tempo (traces-to-logs), logs pipeline -> Loki OTLP, OTLP receiver (gRPC 4317 / HTTP 4318) (+26 more)

### Community 3 - "UCP Integrator Implementation Plan"
Cohesion: 0.16
Nodes (14): Backend Architecture Constitution, Modern C# Code Style, Repository Layout (backend/frontend/mobile/docs), Backend Testing Pyramid (xUnit/Moq/WireMock/Testcontainers), Frontend Architecture Constitution, ESLint Boundary Rules, Feature Public API (index.ts barrel), Mobile-First Responsive Design (+6 more)

### Community 4 - "Domain Building Blocks"
Cohesion: 0.13
Nodes (10): AggregateRoot, DomainEvents, Entity, Id, IDomainEvent, OccurredAt, AggregateRootTests, OtherAggregate (+2 more)

### Community 5 - "package.json"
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

### Community 9 - "EngineHost"
Cohesion: 0.09
Nodes (9): IDefinitionSyntaxChecker, DefinitionDiagnostics, RecordedShop, Url, AgentProfiles, EngineHost, Vault, MockShopTemplateTests (+1 more)

### Community 10 - "TS Node Compiler Options"
Cohesion: 0.11
Nodes (17): compilerOptions, allowImportingTsExtensions, erasableSyntaxOnly, lib, module, moduleDetection, noEmit, noFallthroughCasesInSwitch (+9 more)

### Community 11 - "UcpIntegrator.Api.EndToEndTests.Infrastructure"
Cohesion: 0.12
Nodes (7): CartTests, UcpIntegrator.Api.EndToEndTests.Infrastructure, UcpIntegrator.MockShop.Tests, UcpIntegrator.Api.EndToEndTests.Auth, UcpIntegrator.Api.EndToEndTests.Ucp, UcpIntegrator.Api.EndToEndTests.Connector, UcpIntegrator.Api.EndToEndTests

### Community 12 - "Auth and State Layers"
Cohesion: 0.19
Nodes (11): Auth Flows + OAuth (Google/Facebook), JWT Access + Rotating Refresh Tokens (reuse detection), Auth Feature + Protected Routes, Typed HTTP Client (shared/api), TanStack Query (server state), TanStack Router + Typed URL Search Params, Zod Validation at the Boundary, Zustand (global client state) (+3 more)

### Community 13 - "Solution and Domain Projects"
Cohesion: 0.13
Nodes (9): Microsoft.NET.Sdk, Microsoft.NET.Sdk, coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk (+1 more)

### Community 14 - "UcpIntegrator.Application.Abstractions.Commerce.Models"
Cohesion: 0.05
Nodes (59): ICacheStore, CommercePorts, ICartPort, ICatalogPort, ICustomerPort, IFulfillmentPort, CartRefInput, CatalogLookupInput (+51 more)

### Community 15 - "CheckoutResponse"
Cohesion: 0.03
Nodes (89): IQueryHandler, CartWorkflow, Now, Options, CancelCartCommand, CancelCartCommandHandler, CreateCartCommand, CreateCartCommandHandler (+81 more)

### Community 16 - "httpClient.ts"
Cohesion: 0.06
Nodes (57): changePassword(), fetchCurrentAdmin(), signIn(), signOut(), authKeys, currentAdminQuery, useChangePassword(), useSignIn() (+49 more)

### Community 17 - "GlobalExceptionHandler"
Cohesion: 0.12
Nodes (5): EndpointExtensions, PresentationExtensions, GlobalExceptionHandler, SecurityHeadersMiddleware, UcpIntegrator.Api.Middleware

### Community 18 - "API Project Packages"
Cohesion: 0.17
Nodes (11): Microsoft.NET.Sdk.Web, Microsoft.AspNetCore.OpenApi, Microsoft.EntityFrameworkCore.Design, OpenTelemetry.Exporter.OpenTelemetryProtocol, OpenTelemetry.Extensions.Hosting, OpenTelemetry.Instrumentation.AspNetCore, OpenTelemetry.Instrumentation.Http, OpenTelemetry.Instrumentation.Runtime (+3 more)

### Community 19 - "Frontend Runtime Dependencies"
Cohesion: 0.13
Nodes (15): dependencies, @fontsource-variable/noto-sans, @fontsource-variable/noto-sans-georgian, @fontsource-variable/noto-sans-mono, @hookform/resolvers, i18next, lucide-react, react (+7 more)

### Community 20 - "API Launch Settings"
Cohesion: 0.20
Nodes (9): applicationUrl, commandName, environmentVariables, launchBrowser, launchUrl, ASPNETCORE_ENVIRONMENT, profiles, Api (+1 more)

### Community 21 - "TestPanel.tsx"
Cohesion: 0.06
Nodes (79): Button(), ButtonProps, Variant, variants, CodeArea(), CodeAreaProps, CodeInput(), CodeInputProps (+71 more)

### Community 22 - "Components"
Cohesion: 0.06
Nodes (30): Account Menu, Alert, Buttons, Colors, Components, Design System: UCP Integrator Console, Do:, Do's and Don'ts (+22 more)

### Community 23 - "UcpIntegrator.BuildingBlocks.Results"
Cohesion: 0.06
Nodes (22): ConnectorEndpoints, ICommandHandler, ConnectorUseCaseErrors, UcpIntegrator.Application.Connectors.Queries.GetOperationContracts, UcpIntegrator.Application.Abstractions.Persistence, UcpIntegrator.Application.Connectors.Queries.GetConnectorVersion, UcpIntegrator.Application.Connectors.Commands.DiscardDraft, UcpIntegrator.Application.Connectors.Commands.RunTest (+14 more)

### Community 24 - "contract.zod.ts"
Cohesion: 0.04
Nodes (103): BuyerFields, ContactRequirement, fetchShippingRules(), fetchStoreSettings(), RateKind, saveShippingRules(), saveStoreSettings(), ShippingRate (+95 more)

### Community 25 - "E2E Test Project"
Cohesion: 0.17
Nodes (11): coverlet.collector, FluentAssertions, Microsoft.AspNetCore.Mvc.Testing, Microsoft.NET.Test.Sdk, Testcontainers.PostgreSql, Testcontainers.Redis, WireMock.Net, xunit (+3 more)

### Community 26 - "Architecture Test Project"
Cohesion: 0.25
Nodes (7): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk, NetArchTest.Rules

### Community 27 - "CQRS and Persistence Patterns"
Cohesion: 0.29
Nodes (6): BuildingBlocks Shared Kernel, Dapper Read Persistence, EF Core Write Persistence, FluentValidation Pre-Handler Behavior, Repository Pattern + IUnitOfWork, Serilog Structured Logging

### Community 28 - "StoreSettings"
Cohesion: 0.07
Nodes (20): ConnectorId, StoreProfile, StoreSettings, BuyerFields, Profile, Revision, UpdatedAt, CheckoutSessionConfiguration (+12 more)

### Community 29 - "Application Test Project"
Cohesion: 0.22
Nodes (8): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk, Microsoft.Extensions.DependencyInjection, Moq

### Community 30 - "Integration Test Project"
Cohesion: 0.20
Nodes (9): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, Testcontainers.PostgreSql, Testcontainers.Redis, WireMock.Net, xunit, xunit.runner.visualstudio (+1 more)

### Community 31 - "JsonNode"
Cohesion: 0.10
Nodes (13): OperationFailure, FieldMapping, Fields, Items, Path, Template, ErrorRuleMatcher, ResponseMapper (+5 more)

### Community 32 - "Application/Infra Projects"
Cohesion: 0.33
Nodes (5): Microsoft.NET.Sdk, FluentValidation, FluentValidation.DependencyInjectionExtensions, Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.Options

### Community 33 - "react"
Cohesion: 0.13
Nodes (18): StampProps, StampTone, tones, useConnector(), fetchGatewayHealthy(), overviewKeys, useGatewayHealth(), ConnectorStatus() (+10 more)

### Community 34 - "live-browser.js"
Cohesion: 0.03
Nodes (143): absolutizeUrls(), addManualContextText(), applyGlobalBarLabelState(), applyOriginalAttrsToSvelteAnchor(), applyPlaceholderSizingStyles(), bindEditBadgeProxy(), bufferToBase64(), buildCollapsible() (+135 more)

### Community 35 - "Prettier Config"
Cohesion: 0.40
Nodes (4): printWidth, semi, singleQuote, trailingComma

### Community 36 - "Error"
Cohesion: 0.06
Nodes (26): PlatformErrorCodes, SecretErrors, SecretNameRules, UcpErrors, Error, ErrorType, Conflict, Failure (+18 more)

### Community 37 - "Metrics to Prometheus"
Cohesion: 0.50
Nodes (4): Grafana datasource: Prometheus (default), metrics pipeline -> Prometheus remote write, grafana service, prometheus service

### Community 38 - "connectorFixtures.ts"
Cohesion: 0.11
Nodes (20): admin, mockGateway(), session(), signIn(), rules, settings, run(), at() (+12 more)

### Community 44 - "connectSSE"
Cohesion: 0.06
Nodes (68): abortSvelteComponentInjection(), applyParamDefaults(), applyParamValue(), applySavedParamValues(), buildParamsPanel(), closedClipPath(), completeParameterGenerationIfReady(), completeParameterPublication() (+60 more)

### Community 45 - "el"
Cohesion: 0.06
Nodes (72): actionLabel(), agentStatusText(), applyConfigureBarChrome(), barPaletteForTheme(), bindConfigureCountPillTooltip(), bindConfigureInlineControlHover(), bindConfigureModifierPillHover(), brandMarkSvg() (+64 more)

### Community 46 - "modern-screenshot.umd.js"
Cohesion: 0.09
Nodes (55): ae(), be(), bt(), Ce(), s(), Ct(), de(), dt() (+47 more)

### Community 47 - "setLiveState"
Cohesion: 0.08
Nodes (75): applyLiveBarPreference(), beginNewLiveConfiguration(), cancelEditing(), cancelEditingToPicking(), cancelInsertConfigure(), cleanup(), cleanupAcceptedSession(), clearAnnotations() (+67 more)

### Community 48 - "UcpIntegrator.Application.Abstractions.Identity"
Cohesion: 0.09
Nodes (15): AdminClaims, AdminRoles, All, AuthErrors, UcpIntegrator.Application.Auth.Commands.ChangePassword, UcpIntegrator.Application.Auth.Commands.Logout, UcpIntegrator.Api.Endpoints.Auth, UcpIntegrator.Application.UnitTests.Behaviors (+7 more)

### Community 49 - "connectorApi.ts"
Cohesion: 0.07
Nodes (68): connectorRoute, Alert(), Stamp(), useCurrentAdmin(), Connector, ConnectorTemplate, ConnectorVersion, createConnector() (+60 more)

### Community 50 - "initPageChat"
Cohesion: 0.07
Nodes (56): agentHasWorkInFlight(), armPageChatForTyping(), attachSteerFocusDebug(), attachSteerFocusGuard(), buildSteerProcessingDots(), buildSteerQueueHint(), clearSteerAwaitTimer(), clearSteerFocusRecoverTimer() (+48 more)

### Community 51 - "actOnAgentTarget"
Cohesion: 0.17
Nodes (27): clearStoredManualApplyState(), fetchPendingCount(), handleManualEditActivity(), hidePendingApplyDock(), manualApplyLoadingText(), manualApplyStateKey(), manualEditEventForCurrentPage(), numberOrNull() (+19 more)

### Community 52 - "applyEditing"
Cohesion: 0.09
Nodes (38): abandonForeignSession(), abandonSupersededGo(), applyEditing(), buildLocatorForLeaf(), collectEditableTextRows(), visit(), copyEditContainerContext(), copyEditLeafContext() (+30 more)

### Community 53 - "UcpOptions"
Cohesion: 0.07
Nodes (24): ConnectorTemplate, IConnectorTemplates, IPlatformProfileFetcher, ConnectorTemplateDto, ListConnectorTemplatesQuery, ListConnectorTemplatesQueryHandler, UcpNegotiator, UcpOptions (+16 more)

### Community 54 - "UcpIntegratorDbContext"
Cohesion: 0.05
Nodes (20): DependencyInjection, DependencyInjection, IdentityServiceCollectionExtensions, BootstrapAdminOptions, Email, Password, IdentityTableNames, DatabaseInitializer (+12 more)

### Community 55 - "IRefreshTokenStore"
Cohesion: 0.14
Nodes (12): IAccessTokenIssuer, IRefreshTokenStore, IssuedToken, ChangePasswordCommand, ChangePasswordCommandHandler, LoginCommandHandler, RefreshSessionCommand, RefreshSessionCommandHandler (+4 more)

### Community 56 - "mountSvelteComponentVariant"
Cohesion: 0.18
Nodes (17): acceptedDomAlreadyClean(), clearHandledWrapperReloadStamp(), commitAcceptedSvelteComponentToDom(), commitAcceptedVariantToDom(), deferredRecoverySuperseded(), ensureAcceptedDomClean(), findAcceptedRuntimeWrappers(), handledWrapperReloadKey() (+9 more)

### Community 57 - "MappingEditor.tsx"
Cohesion: 0.11
Nodes (36): countMapped(), MappingEditor(), pick(), MappingEditorProps, MappingRow(), MappingRowProps, PathField(), PathFieldProps (+28 more)

### Community 58 - "live.md"
Cohesion: 0.07
Nodes (27): Step 1: Parse the request, Step 2: Reuse the page, then start, Step 3: Generate, Step 4: Accept and close, Cleanup, Exit, First-time setup, Handle `accept` (+19 more)

### Community 59 - "UcpIntegrator.Domain.Connectors.Definitions"
Cohesion: 0.04
Nodes (24): OperationKeys, ConnectorHttp, RequestBuilderTests, UcpIntegrator.Infrastructure.IntegrationTests.Connectors.Engine, UcpIntegrator.Infrastructure.Connectors.Declarative.Requests, UcpIntegrator.Domain.Connectors.Operations, UcpIntegrator.Domain.UnitTests.Connectors, UcpIntegrator.Infrastructure.Connectors (+16 more)

### Community 60 - "OperationExecutorTests"
Cohesion: 0.13
Nodes (11): OperationDefinition, Body, Errors, Headers, Method, Path, Query, Response (+3 more)

### Community 61 - "Application/DependencyInjection.cs"
Cohesion: 0.07
Nodes (15): UcpHeaders, ChangePasswordCommandValidator, LoginCommandValidator, ValidationFailure, CreateConnectorCommandValidator, SaveDraftCommandValidator, SetSecretCommandValidator, SaveShippingRulesCommandValidator (+7 more)

### Community 62 - "Responsive Design"
Cohesion: 0.08
Nodes (22): Assess Adaptation Challenge, Content Adaptation, Desktop Adaptation (Mobile → Desktop), Email Adaptation (Web → Email), Implement Adaptations, Layout Adaptation Techniques, Mobile Adaptation (Desktop → Mobile), Adaptation Strategies (+14 more)

### Community 63 - "jsonDiff"
Cohesion: 0.30
Nodes (11): useVersion(), VersionDiff(), ChangeList(), marks, capabilityShifts(), PublishSummary(), Shift, Change (+3 more)

### Community 64 - "typeset.md"
Cohesion: 0.05
Nodes (37): Craft (deprecated alias), Impeccable Documenter, Input Contract, Output Contract, Workflow, Monorepo notes, Opting out of the boot check, Step 1: Run the pass (+29 more)

### Community 65 - "SKILL.md"
Cohesion: 0.08
Nodes (21): Craft floor, Refuse, Verify, Extract Flow, Step 1: Discover the Design System, Step 2: Identify Patterns, Step 3: Plan Extraction, Step 4: Extract & Enrich (+13 more)

### Community 66 - "react-i18next"
Cohesion: 0.08
Nodes (33): App(), Providers(), queryClient, changePasswordRoute, fulfillmentRoute, overviewRoute, Register, rootRoute (+25 more)

### Community 67 - "createLiveBrowserDomHelpers"
Cohesion: 0.16
Nodes (15): createLiveBrowserDomHelpers(), activeElementDeep(), cloneWithoutChrome(), copyTextViaSelection(), cssId(), liveUiRoot(), makeFrozenAnchor(), raiseHitModal() (+7 more)

### Community 68 - "UcpIntegrator.Application.Ucp.Models.Common"
Cohesion: 0.04
Nodes (32): CheckoutPaths, UcpSeverity, UcpErrorCodes, UcpTestSessions, UcpIntegrator.Application.Ucp.Negotiation, UcpIntegrator.Application.Carts.Queries.GetCart, UcpIntegrator.Application.Ucp.Mapping, UcpIntegrator.Application.Ucp.Models.Profile (+24 more)

### Community 69 - "animate.md"
Cohesion: 0.09
Nodes (20): Accessibility and control, Choose material by meaning, Find the job, Hover, Implement to the runtime, Set the motion thesis, Timing and easing, Verify (+12 more)

### Community 70 - "RunTestCommandHandlerTests"
Cohesion: 0.11
Nodes (16): HttpExchange, HttpRequestRecord, HttpResponseRecord, IOperationExecutor, ISampleInputRenderer, ITestRunStore, RunTestCommand, RunTestCommandHandler (+8 more)

### Community 71 - "Impeccable Asset Producer"
Cohesion: 0.10
Nodes (18): Core Rule, Decision Comps, Impeccable Asset Producer, Input Contract, Output Contract, Review handoff, The job, Act on the receipt (+10 more)

### Community 72 - "IReadOnlyList"
Cohesion: 0.06
Nodes (38): ApplyDiscountCodesInput, CartLineInput, AppliedDiscount, CanonicalCart, CartLine, FulfillmentOption, Money, LookupResolver (+30 more)

### Community 73 - "createLiveBrowserSessionState"
Cohesion: 0.19
Nodes (17): createLiveBrowserSessionState(), clearHandled(), clearScrollY(), clearSession(), isHandled(), loadSession(), markHandled(), nextCheckpointRevision() (+9 more)

### Community 74 - "captureElementToBlob"
Cohesion: 0.09
Nodes (34): applyPlaceholderDimensions(), averageRgb01(), beginEditPin(), buildAnnotationsForCapture(), buildPinElement(), cancelEditingPin(), captureElementFromRenderedAncestor(), captureElementToBlob() (+26 more)

### Community 75 - "microsoft_extensions_options"
Cohesion: 0.10
Nodes (11): UcpIntegrator.Application.Abstractions.Idempotency, UcpIntegrator.Infrastructure.Identity.Seeding, UcpIntegrator.Application.Abstractions.Caching, UcpIntegrator.Infrastructure.Idempotency, UcpIntegrator.Infrastructure.Caching, UcpIntegrator.Infrastructure.IntegrationTests.Security, UcpIntegrator.Infrastructure.Identity.Tokens, UcpIntegrator.Infrastructure.IntegrationTests.Caching (+3 more)

### Community 76 - ".CreateSessionClient"
Cohesion: 0.13
Nodes (5): ForcedPasswordChangeTests, LoginTests, SessionTests, ProfileBody, SessionBody

### Community 77 - "ConnectorDefinition"
Cohesion: 0.12
Nodes (16): OperationExecution, Succeeded, ConnectorDefinition, AllowedUrls, Auth, BaseUrl, Headers, Operations (+8 more)

### Community 78 - "Generate Report"
Cohesion: 0.12
Nodes (15): 1. Accessibility (A11y), 2. Performance, 3. Theming, 4. Responsive Design, 5. Implementation Integrity (CRITICAL), Audit Health Score, Detailed Findings by Severity, Diagnostic Scan (+7 more)

### Community 79 - "resumeSession"
Cohesion: 0.09
Nodes (41): applySavedSessionMeta(), captureAndEmit(), checkpointPayload(), clampVariantIndex(), clearHandled(), compileShader(), elementMatchesOriginalMarkup(), enterRecoveryWaitingForAnchor() (+33 more)

### Community 80 - "new-work-world.md"
Cohesion: 0.13
Nodes (11): Comps, Directions, Operate, Comps, Directions, Persuade and Experience, Comps, Directions (+3 more)

### Community 81 - "One-Command docker-compose Local Stack"
Cohesion: 0.14
Nodes (11): Authorization: Roles + Scopes + Resource-based, Containerization & GitHub Actions CI/CD, CORS, Transport & OWASP Hardening, IEventBus / IMessagePublisher (RabbitMQ), One-Command docker-compose Local Stack, OpenTelemetry -> Grafana Stack, Worker Service Project, Frontend as Compose Service (port 5173, VITE_API_URL) (+3 more)

### Community 82 - ".RunCoreAsync"
Cohesion: 0.13
Nodes (7): UcpEndpoints, ResultHttpExtensions, UcpHttpResponse, UcpPipeline, UcpProtocolErrors, UcpRoute, UcpProtocolError

### Community 83 - "New visual work"
Cohesion: 0.14
Nodes (14): 1. Decide what is already true, 2. Ask what will change the work, 3. Choose the right amount of invention, 4. Commit the world, 5. Record the decision, 6. Build with full commitment, 7. Inspect and finish, Both paths (+6 more)

### Community 85 - "IEndpointGroup"
Cohesion: 0.13
Nodes (8): IEndpointGroup, WellKnownEndpoints, ICurrentUser, Id, CurrentUser, Id, ProbeEndpoints, UcpIntegrator.Api.Endpoints

### Community 86 - "UcpIntegrator.Application.Abstractions.Security"
Cohesion: 0.13
Nodes (8): SetSecretRequest, SecretEndpoints, UcpIntegrator.Api.Endpoints.Secrets, UcpIntegrator.Application.Secrets.Queries.ListSecrets, UcpIntegrator.Application.Abstractions.Security, UcpIntegrator.Api.Endpoints.Secrets.Contracts, UcpIntegrator.Application.Secrets.Commands.SetSecret, UcpIntegrator.Application.Secrets.Commands.DeleteSecret

### Community 87 - "StoredTestRun"
Cohesion: 0.18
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

### Community 92 - "ShopStore"
Cohesion: 0.16
Nodes (12): Cart, Coupons, Currency, Customer, Items, ShippingAddress, ShippingMethodId, Token (+4 more)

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

### Community 98 - "UcpIntegrator.MockShop.Store"
Cohesion: 0.09
Nodes (15): CatalogEndpoints, CustomerEndpoints, NewOrder, OrderEndpoints, HostedPaymentPage, PaymentEndpoints, PaymentRequest, SavedCardPayment (+7 more)

### Community 99 - "ApiFactory"
Cohesion: 0.09
Nodes (5): ConnectorLifecycleTests, CanonicalJsonTests, AuthorityBindingTests, UcpAgentHeaderTests, OutboundGuardTests

### Community 100 - "clarify.md"
Cohesion: 0.18
Nodes (10): Actions and navigation, Audit the language, Errors and permissions, Forms, Help and instructional text, Loading, empty, and success states, Rewrite by function, Set the message hierarchy (+2 more)

### Community 101 - "Generate Combined Critique Report"
Cohesion: 0.18
Nodes (11): All Findings, Design Health Score, Design Specificity Verdict, Generate Combined Critique Report, Minor Observations, Overall Impression, Persona Red Flags, Priority Issues (+3 more)

### Community 102 - "Nielsen's 10 Heuristics"
Cohesion: 0.18
Nodes (11): 10. Help and Documentation, 1. Visibility of System Status, 2. Match Between System and Real World, 3. User Control and Freedom, 4. Consistency and Standards, 5. Error Prevention, 6. Recognition Rather Than Recall, 7. Flexibility and Efficiency of Use (+3 more)

### Community 103 - ".CreateDb"
Cohesion: 0.19
Nodes (3): PostgresDatabase, DataSource, LocalKeyVaultTests

### Community 104 - ".Complete"
Cohesion: 0.10
Nodes (5): DefinitionPointer, ConnectorManifestTests, ConnectorTests, DefinitionRulesTests, TestDefinitions

### Community 105 - "onboard.md"
Cohesion: 0.04
Nodes (42): Assess Onboarding Needs, Context Over Ceremony, Contextual Help, Design Onboarding Experiences, Documentation & Help, Empty State Design, Feature Discovery & Adoption, Guided Tours & Walkthroughs (+34 more)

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

### Community 111 - "DateTimeOffset"
Cohesion: 0.13
Nodes (5): InitialAdminIdentity, ConnectorsAndVault, UcpSessionsAndSettings, UcpIntegratorDbContextModelSnapshot, UcpIntegrator.Infrastructure.Persistence.Migrations

### Community 112 - "RefreshTokenStoreTests"
Cohesion: 0.14
Nodes (7): Redeemed, RefreshTokenRedemption, Rejected, Reused, RefreshTokenStore, ManualClock, RefreshTokenStoreTests

### Community 113 - "Common Cognitive Load Violations"
Cohesion: 0.22
Nodes (9): 1. The Wall of Options, 2. The Memory Bridge, 3. The Hidden Navigation, 4. The Jargon Barrier, 5. The Visual Noise Floor, 6. The Inconsistent Pattern, 7. The Multi-Task Demand, 8. The Context Switch (+1 more)

### Community 114 - "ConnectorManifest"
Cohesion: 0.11
Nodes (13): PaymentPath, CashOnDelivery, HostedPage, SavedToken, WalletToken, ConnectorManifest, IsComplete, PortSupport (+5 more)

### Community 115 - "ShippingRuleSet"
Cohesion: 0.04
Nodes (44): IActiveConnector, ISettingsReadService, SaveShippingRulesCommand, SaveShippingRulesCommandHandler, ShippingRateDto, ShippingRulesDto, GetShippingRulesQuery, GetShippingRulesQueryHandler (+36 more)

### Community 116 - "Operate mode depth (and Read notes)"
Cohesion: 0.22
Nodes (9): Color, Components, Layout, Motion, Operate mode depth (and Read notes), Product constraints, Product permissions, The product slop test (+1 more)

### Community 117 - "Shape"
Cohesion: 0.22
Nodes (8): Cadence, Confirm and stop, Phase 1: Discovery interview, Phase 2: Resolve the design direction, Phase 3: Write the brief, Round 1: purpose, people, and outcome, Round 2: material, behavior, and boundaries, Shape

### Community 118 - ".Success"
Cohesion: 0.09
Nodes (11): OAuth2TokenCache, RequestAuthenticator, SecretRedactor, OperationExecutor, OutboundOptions, AllowPrivateNetworks, MaxResponseBytes, TraceBodyBytes (+3 more)

### Community 119 - "/complete Checkout Pipeline"
Cohesion: 0.42
Nodes (9): ADR-0003: Platform is source of truth; thin session, ADR-0004: AP2 mandate verification and cart re-validation on /complete, AP2 v0.2 Mandate, CheckoutSession (thin session record), /complete Checkout Pipeline, ICartPort, Idempotency-Key handling (Redis), mandate_scope_mismatch error (+1 more)

### Community 120 - "Product"
Cohesion: 0.11
Nodes (11): CatalogSeed, Product, Category, Description, Id, Names, Price, RegularPrice (+3 more)

### Community 121 - "Android platform"
Cohesion: 0.25
Nodes (8): Android platform, Color & theming, Components & motion, Layout & structure, The Android slop test, Touch targets, Typography, Verifying the build

### Community 122 - "colorize.md"
Cohesion: 0.25
Nodes (7): Apply at system scale, Audit before choosing, Choose a strategy, Contrast and perception, Live-mode signature params, Verify, Visitor mode

### Community 123 - "Persona-Based Design Testing"
Cohesion: 0.25
Nodes (8): 1. Impatient Power User: "Alex", 2. Confused First-Timer: "Jordan", 3. Accessibility-Dependent User: "Sam", 4. Deliberate Stress Tester: "Riley", 5. Distracted Mobile User: "Casey", Persona-Based Design Testing, Project-Specific Personas, Selecting Personas

### Community 124 - "actOnAgentTarget"
Cohesion: 0.24
Nodes (19): actOnAgentTarget(), agentTargetBusyReason(), agentTargetOverlayGone(), agentTargetTaken(), claimAgentTarget(), claimAndActOnAgentTarget(), declineAgentTargetBusy(), declineAgentTargetUnresolvable() (+11 more)

### Community 125 - "optimize.md"
Cohesion: 0.14
Nodes (13): Animation Performance, Assess Performance Issues, Core Web Vitals Optimization, Cumulative Layout Shift (CLS < 0.1), Interaction to Next Paint (INP < 200ms), Largest Contentful Paint (LCP < 2.5s), Loading Performance, Network Optimization (+5 more)

### Community 126 - "ADR-0007: Security model"
Cohesion: 0.32
Nodes (8): ADR-0007: Security model, Agent Registry, IKeyVault, IOrderEventSource, Signed Order Webhooks via Outbox + RabbitMQ, PII Field Encryption, Masking and Retention, RFC 9421 Agent Signature Authentication, Worker Service

### Community 127 - "UcpIntegrator.Infrastructure.csproj"
Cohesion: 0.18
Nodes (10): Microsoft.NET.Sdk, Dapper, EFCore.NamingConventions, JsonPath.Net, Microsoft.AspNetCore.Authentication.JwtBearer, Microsoft.AspNetCore.Identity.EntityFrameworkCore, Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore, Npgsql.EntityFrameworkCore.PostgreSQL (+2 more)

### Community 128 - ".Bind"
Cohesion: 0.13
Nodes (7): CanonicalJson, Options, LenientStringConverter, UcpJson, Options, ConnectorJson, Options

### Community 129 - "microsoft_entityframeworkcore"
Cohesion: 0.06
Nodes (19): CartErrors, CartSessionStatus, Active, Canceled, ShippingRuleErrors, StoreSettingsErrors, DapperConventions, UcpIntegrator.Infrastructure.IntegrationTests.Identity (+11 more)

### Community 130 - "Impeccable Finish Reviewer"
Cohesion: 0.29
Nodes (6): Checks, in order, Disposition, Impeccable Finish Reviewer, Input Contract, Output Contract, Verdict Pass

### Community 131 - "Impeccable Manual Edit Applier"
Cohesion: 0.29
Nodes (6): Checks, Entry Atomicity, Impeccable Manual Edit Applier, Input Contract, Output Contract, Workflow

### Community 132 - "JsonObject"
Cohesion: 0.13
Nodes (6): AuthClientExtensions, SettingsTests, UcpJsonClient, RecordedExchanges, All, ShopApiTests

### Community 133 - "Impeccable Manual Edit Applier"
Cohesion: 0.29
Nodes (6): Checks, Entry Atomicity, Impeccable Manual Edit Applier, Input Contract, Output Contract, Workflow

### Community 134 - "live-browser-ignores.js"
Cohesion: 0.52
Nodes (6): globToRegex(), matchesScope(), normalizeIgnoreRule(), normalizeIgnoreValue(), pageCandidates(), resolveDetectIgnores()

### Community 135 - "OrderStatus"
Cohesion: 0.15
Nodes (11): OrderStatus, Cancelled, Completed, Failed, OnHold, Paid, Pending, Processing (+3 more)

### Community 136 - "Impeccable Motion Reviewer"
Cohesion: 0.33
Nodes (5): Checks, in order, Impeccable Motion Reviewer, Input Contract, Output Contract, Verdict Pass

### Community 137 - "OperationContract"
Cohesion: 0.22
Nodes (8): CommercePort, Cart, Catalog, Customer, Fulfillment, Order, OrderEvents, Payment

### Community 138 - "ErrorRule"
Cohesion: 0.12
Nodes (14): ConditionOperator, EqualTo, Exists, Missing, NotEqualTo, ErrorCondition, Operator, Path (+6 more)

### Community 139 - "ConnectorAuth"
Cohesion: 0.08
Nodes (21): AuthScheme, ApiKey, Basic, Hmac, None, OAuth2ClientCredentials, ConnectorAuth, ClientId (+13 more)

### Community 140 - "Customer"
Cohesion: 0.14
Nodes (11): Address, Customer, Addresses, Cards, Email, Id, Name, Phone (+3 more)

### Community 141 - "OperationFailure"
Cohesion: 0.22
Nodes (8): FailureStage, Configuration, Contract, Input, Mapping, Platform, Request, Transport

### Community 142 - "Impeccable Documenter"
Cohesion: 0.40
Nodes (4): Impeccable Documenter, Input Contract, Output Contract, Workflow

### Community 143 - "UcpIntegrator.Api.Authorization"
Cohesion: 0.15
Nodes (7): AuthorizationPolicies, AuthRateLimitOptions, PermitLimit, Window, RateLimitPolicies, SecurityExtensions, UcpIntegrator.Api.Authorization

### Community 147 - "DateTimeOffset"
Cohesion: 0.07
Nodes (22): Connector, ActiveVersion, ActiveVersionNumber, CreatedAt, Name, OpenDraft, Revision, Versions (+14 more)

### Community 148 - "Scoring the report"
Cohesion: 0.50
Nodes (4): Issue Severity (P0–P3), Reference Material, Score Summary, Scoring the report

### Community 151 - "UcpIntegrator.MockShop.Carts"
Cohesion: 0.27
Nodes (5): AppliedCoupon, CartTotals, Pricing, ShippingMethod, UcpIntegrator.MockShop.Carts

### Community 153 - "PaymentOutcomeStatus"
Cohesion: 0.33
Nodes (5): PaymentOutcomeStatus, Deferred, Failed, Paid, Redirect

### Community 154 - "VersionRecord"
Cohesion: 0.17
Nodes (12): VersionRecord, BasedOn, CreatedAt, Definition, DefinitionRevision, Id, IsActive, Number (+4 more)

### Community 155 - "ShopStore"
Cohesion: 0.11
Nodes (15): Order, CreatedAt, Currency, CustomerId, Id, Items, PaymentMethod, Status (+7 more)

### Community 157 - "ProductView"
Cohesion: 0.06
Nodes (32): CanonicalProduct, CanonicalVariant, ItemReference, ProductMapping, AvailabilityView, CategoryView, DescriptionView, InputCorrelation (+24 more)

### Community 158 - "TestRunRecord"
Cohesion: 0.20
Nodes (10): TestRunRecord, DefinitionRevision, FinishedAt, Id, Kind, Passed, Results, StartedAt (+2 more)

### Community 159 - "CheckoutSession"
Cohesion: 0.06
Nodes (27): CheckoutStatusNames, CheckoutSession, AgentProfileUrl, CanceledAt, CartId, CreatedAt, Currency, ExpiresAt (+19 more)

### Community 160 - "UcpIntegrator.MockShop.Tests.csproj"
Cohesion: 0.20
Nodes (8): Microsoft.NET.Sdk.Web, coverlet.collector, FluentAssertions, Microsoft.AspNetCore.Mvc.Testing, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk

### Community 161 - "Mapping a store platform"
Cohesion: 0.20
Nodes (9): Credentials, Error rules, Lifecycle, Mapping a store platform, Outbound safety, Response mapping, Templates, The definition (+1 more)

### Community 162 - "UcpIntegrator.Api.Endpoints.Connector.Contracts"
Cohesion: 0.22
Nodes (5): CreateConnectorRequest, RunTestRequest, SaveDraftRequest, StartDraftRequest, UcpIntegrator.Api.Endpoints.Connector.Contracts

### Community 164 - "FulfillmentDestination"
Cohesion: 0.04
Nodes (44): FulfillmentDestination, Address, AddressCountry, AddressLocality, AddressRegion, District, ExtendedAddress, FirstName (+36 more)

### Community 165 - "ShopOptions"
Cohesion: 0.17
Nodes (9): ApiKeyFilter, ShopOptions, ApiKey, PublicBaseUrl, Webhooks, ShopServiceCollectionExtensions, WebhookOptions, Secret (+1 more)

### Community 167 - ".Render"
Cohesion: 0.12
Nodes (4): DefinitionSyntaxChecker, ScribanSandbox, ScriptValues, ScribanSandboxTests

### Community 168 - "CartEndpoints"
Cohesion: 0.25
Nodes (6): CartEndpoints, CartItemRequest, CartItems, CouponCodes, NewCart, ShippingChoice

### Community 169 - ".Map"
Cohesion: 0.13
Nodes (9): AuthEndpoints, AuthSessionResponse, ChangePasswordRequest, LoginRequest, RefreshTokenCookie, AdminProfileDto, GetCurrentUserQuery, GetCurrentUserQueryHandler (+1 more)

### Community 170 - "UcpIntegrator.BuildingBlocks.Results"
Cohesion: 0.04
Nodes (19): FulfillmentKind, Pickup, Shipping, PaymentInstrument, PaymentInstrumentType, CashOnDelivery, HostedPage, WalletToken (+11 more)

### Community 171 - "Handle `generate`"
Cohesion: 0.12
Nodes (16): 1. Read the screenshot (if present), 2. Wrap the element, 3. Load the action's reference, 4. Plan three variants: identity first, then mode, then axes, 5. Apply the freeform prompt (if present), 6. Deliver variants, 7. Parameters (composition-sized, 0-4 per variant), 8. Signal done (+8 more)

### Community 172 - ".Assess"
Cohesion: 0.11
Nodes (12): BuyerIdentity, CanonicalAddress, AddressMapping, BuyerMapping, UcpBuyer, Email, FirstName, LastName (+4 more)

### Community 173 - "audit.native.md"
Cohesion: 0.12
Nodes (15): 1. Accessibility (VoiceOver / TalkBack), 2. Performance, 3. Appearance & Theming, 4. Platform Conformance (CRITICAL), 5. Adaptivity, Audit Health Score, Detailed Findings by Severity, Diagnostic Scan (+7 more)

### Community 174 - "/impeccable hooks"
Cohesion: 0.33
Nodes (6): Constraints, Failure modes, Flow, /impeccable hooks, Routing, Triage findings

### Community 175 - "StoredTestRun"
Cohesion: 0.15
Nodes (12): StoredTestRun, DefinitionRevision, FinishedAt, Id, Kind, OperationKeys, Passed, Results (+4 more)

### Community 176 - "new-work-comp.md"
Cohesion: 0.14
Nodes (11): Comp-led: the comp is a measured contract, New visual work: the comp-led build, Containment, Painted material, Region map, What varies independently, After approval: the comp becomes a spec, Generate three compositional options (+3 more)

### Community 177 - ".For"
Cohesion: 0.10
Nodes (12): CapabilityDeclaration, ExtendsOnWire, IsExtension, ProfileMetadata, ServiceDeclaration, CapabilityNegotiator, BusinessCapabilities, BusinessProfileBuilder (+4 more)

### Community 178 - "CheckoutRequest"
Cohesion: 0.08
Nodes (23): CartRequest, Buyer, Context, Discounts, LineItems, CatalogLookupRequest, CheckoutRequest, Buyer (+15 more)

### Community 179 - "RedisStoreTests"
Cohesion: 0.11
Nodes (8): RedisCacheStore, RedisHealthCheck, RedisOptions, ConnectionString, KeyPrefix, RedisServiceCollectionExtensions, CachedThing, RedisStoreTests

### Community 180 - "ConnectorRecord"
Cohesion: 0.29
Nodes (7): ConnectorRecord, ActiveDefinition, ActiveVersionNumber, CreatedAt, Id, Name, Revision

### Community 181 - "ApiFactory"
Cohesion: 0.10
Nodes (9): ApiFactory, Shop, ApiTestGroup, LivenessProbeTests, OpenApiExposureTests, UcpApiFactory, Agents, UcpApiTestGroup (+1 more)

### Community 184 - "SettingsEndpoints.cs"
Cohesion: 0.11
Nodes (12): SaveShippingRulesRequest, UpdateStoreSettingsRequest, SettingsEndpoints, UcpIntegrator.Application.Store.Dtos, UcpIntegrator.Application.Store.Commands.UpdateStoreSettings, UcpIntegrator.Application.Shipping.Queries.GetShippingRules, UcpIntegrator.Application.Shipping.Commands.SaveShippingRules, UcpIntegrator.Application.Shipping.Dtos (+4 more)

### Community 185 - ".CreateAgentClient"
Cohesion: 0.14
Nodes (3): CatalogTests, CheckoutTests, DiscoveryTests

### Community 186 - "TimeSpan"
Cohesion: 0.18
Nodes (6): IdempotencyClaim, IIdempotencyStore, StoredResponse, Entry, RedisIdempotencyStore, ProfileFetchLimits

### Community 187 - "Guid"
Cohesion: 0.22
Nodes (5): AdminAccount, IIdentityService, AdminUser, MustChangePassword, IdentityService

### Community 188 - "prepare.py"
Cohesion: 0.23
Nodes (4): call(), main(), parse(), wait_until_healthy()

### Community 189 - "OperationContract"
Cohesion: 0.16
Nodes (8): OperationContract, Key, ResultName, OperationContracts, All, OperationCatalog, All, OperationDescriptor

### Community 190 - "ConnectorReadService"
Cohesion: 0.19
Nodes (5): TestRunKind, Full, Operation, TestRunStore, ConnectorReadService

### Community 192 - "ConnectorPersistenceTests"
Cohesion: 0.36
Nodes (3): ConnectorRepository, UnitOfWork, ConnectorPersistenceTests

### Community 193 - "JwtOptions"
Cohesion: 0.14
Nodes (9): JwtAccessTokenIssuer, JwtOptions, AccessTokenLifetime, Audience, Issuer, RefreshTokenLifetime, SigningKeyPem, JwtSigningKey (+1 more)

### Community 194 - "StoreRecord"
Cohesion: 0.17
Nodes (12): StoreRecord, Currency, Name, PrivacyUrl, RequireContact, RequireDistrict, RequireFullName, RequireLandmark (+4 more)

### Community 195 - "UCP in the gateway"
Cohesion: 0.17
Nodes (11): Buyer fields, Catalog cache, Conformance, Contract, Errors, Fulfillment, Idempotency and request ids, Negotiation (+3 more)

### Community 196 - "scripts"
Cohesion: 0.17
Nodes (12): scripts, api:generate, build, dev, e2e, format, format:check, lint (+4 more)

### Community 197 - ".TryParse"
Cohesion: 0.33
Nodes (4): BareItem, Member, StructuredDictionary, UcpAgentHeader

### Community 198 - "Responsive Design"
Cohesion: 0.20
Nodes (10): Breakpoints: Content-Driven, Detect Input Method, Not Just Screen Size, Layout Adaptation Patterns, Mobile-First: Write It Right, Picture Element for Art Direction, Responsive Design, Responsive Images: Get It Right, Safe Areas: Handle the Notch (+2 more)

### Community 199 - "i18n.ts"
Cohesion: 0.24
Nodes (6): i18n, initialLocale(), isLocale(), Locale, keysOf(), i18next

### Community 200 - "ConnectorVersionStatus"
Cohesion: 0.25
Nodes (6): ConnectorRow, VersionSummaryDto, ConnectorVersionStatus, Draft, Published, Tested

### Community 201 - "CatalogSearchRequest"
Cohesion: 0.22
Nodes (7): CatalogSearchFilters, CatalogSearchRequest, Context, Filters, Pagination, Query, PaginationRequest

### Community 203 - "iOS platform"
Cohesion: 0.22
Nodes (9): Color & materials, Components & controls, iOS platform, Layout & structure, Motion, The iOS slop test, Touch targets, Typography (+1 more)

### Community 204 - "IdempotencyClaimOutcome"
Cohesion: 0.29
Nodes (6): IdempotencyClaimOutcome, Claimed, InProgress, PayloadMismatch, Replay, StoreUnavailable

### Community 205 - "Impeccable Finish Reviewer"
Cohesion: 0.29
Nodes (6): Checks, in order, Disposition, Impeccable Finish Reviewer, Input Contract, Output Contract, Verdict Pass

### Community 206 - "main.tsx"
Cohesion: 0.29
Nodes (5): root, @fontsource-variable/noto-sans, @fontsource-variable/noto-sans-georgian, @fontsource-variable/noto-sans-mono, react-dom

### Community 207 - "FieldMappingShape"
Cohesion: 0.33
Nodes (5): FieldMappingShape, Ambiguous, Fields, List, Value

### Community 209 - "HostingEnvironment"
Cohesion: 0.33
Nodes (5): HostingEnvironment, ApplicationName, ContentRootFileProvider, ContentRootPath, EnvironmentName

### Community 210 - "bolder.md"
Cohesion: 0.33
Nodes (5): Before you finish, Scope is sovereign, The amplification, The skeleton test, Why it reads flat

### Community 211 - "ADR-0011: Hand-written UCP wire models, checked against the vendored schemas"
Cohesion: 0.40
Nodes (4): ADR-0011: Hand-written UCP wire models, checked against the vendored schemas, Consequences, Context, Decision

### Community 212 - "vite.config.ts"
Cohesion: 0.40
Nodes (3): @tailwindcss/vite, vite, @vitejs/plugin-react

### Community 213 - "RulesRecord"
Cohesion: 0.50
Nodes (4): RulesRecord, Currency, Rates, Revision

## Ambiguous Edges - Review These
- `Admin Roles (Admin, Integrator, Viewer)` → `Frontend Architecture Constitution`  [AMBIGUOUS]
  frontend/ucp-integrator-ui/PRODUCT.md · relation: references

## Knowledge Gaps
- **603 isolated node(s):** `PermitLimit`, `Window`, `Microsoft.AspNetCore.OpenApi`, `Microsoft.EntityFrameworkCore.Design`, `OpenTelemetry.Exporter.OpenTelemetryProtocol` (+598 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 1564 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **28 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `init()` connect `setLiveState` to `typeset.md`, `SKILL.md`, `live-browser.js`, `captureElementToBlob`, `Init flow`, `el`, `resumeSession`, `initPageChat`, `actOnAgentTarget`, `live.md`?**
  _High betweenness centrality (0.046) - this node is a cross-community bridge._
- **What connects `PermitLimit`, `Window`, `Microsoft.AspNetCore.OpenApi` to the rest of the system?**
  _603 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `.Failure` be split into smaller, more focused modules?**
  _Cohesion score 0.0946938775510204 - nodes in this community are weakly interconnected._
- **Why does `url()` connect `live.md` to `httpClient.ts`?**
  _High betweenness centrality (0.026) - this node is a cross-community bridge._
- **Should `CI and Telemetry Pipeline` be split into smaller, more focused modules?**
  _Cohesion score 0.06747638326585695 - nodes in this community are weakly interconnected._
- **Why does `UcpIntegrator.BuildingBlocks.Results` connect `UcpIntegrator.BuildingBlocks.Results` to `microsoft_entityframeworkcore`, `UcpIntegrator.Application.Ucp.Models.Common`, `Error`, `microsoft_extensions_options`, `Guid`, `UcpIntegrator.Application.Abstractions.Identity`, `.RunCoreAsync`, `UcpIntegrator.Application.Abstractions.Security`, `UcpIntegrator.BuildingBlocks.Results`, `SettingsEndpoints.cs`, `UcpIntegrator.Domain.Connectors.Definitions`, `Application/DependencyInjection.cs`?**
  _High betweenness centrality (0.024) - this node is a cross-community bridge._

### Low-confidence Hints
_AMBIGUOUS edges — the extractor was unsure. Verify before acting on these._

- **What is the exact relationship between `Admin Roles (Admin, Integrator, Viewer)` and `Frontend Architecture Constitution`?**
  _Edge tagged AMBIGUOUS (relation: references) - confidence is low._