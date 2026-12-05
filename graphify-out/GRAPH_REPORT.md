# Graph Report - ucp-integrator  (2026-12-05)

## Corpus Check
- 1100 files · ~349,659 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 25 file(s) not represented in the graph (top: (none) 16, .props 4, .cmd 1)

## Summary
- 6300 nodes · 17375 edges · 238 communities (207 shown, 31 thin omitted)
- Extraction: 93% EXTRACTED · 7% INFERRED · 0% AMBIGUOUS · INFERRED: 1144 edges (avg confidence: 0.84)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `bad44dab`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- ADR Decision Process
- Result
- CI and Telemetry Pipeline
- UCP Integrator Implementation Plan
- AggregateRoot
- package.json
- Frontend Dev Dependencies
- TS App Compiler Options
- Clean Architecture Layers
- UcpOptions
- TS Node Compiler Options
- .CreateAgentClient
- Auth and State Layers
- Solution and Domain Projects
- UcpIntegrator.Application.Abstractions.Commerce.Models
- ICommandHandler
- contract.zod.ts
- SecurityHeadersMiddleware
- API Project Packages
- Frontend Runtime Dependencies
- API Launch Settings
- Store settings and fulfillment (Phase 3)
- Components
- UcpIntegrator.BuildingBlocks.Results
- contract.zod.ts
- E2E Test Project
- Architecture Test Project
- CQRS and Persistence Patterns
- TimeProvider
- Application Test Project
- Integration Test Project
- JsonNode
- Application/Infra Projects
- router.tsx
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
- ConnectorPage.tsx
- initPageChat
- actOnAgentTarget
- applyEditing
- PolicySheet.tsx
- UcpIntegratorDbContext
- Task
- mountSvelteComponentVariant
- MappingEditor.tsx
- live.md
- UcpIntegrator.Domain.Connectors.Definitions
- PlatformProfileFetcherTests
- UcpIntegrator.Domain.Agents
- Responsive Design
- agentsApi.ts
- typeset.md
- SKILL.md
- system_net
- createLiveBrowserDomHelpers
- UcpIntegrator.Application.Abstractions.Commerce.Models
- animate.md
- .HandleAsync
- Impeccable Asset Producer
- IReadOnlyList
- createLiveBrowserSessionState
- captureElementToBlob
- UcpIntegrator.Application.Abstractions.Security
- ApiFactory
- ConnectorDefinition
- Generate Report
- resumeSession
- new-work.md
- One-Command docker-compose Local Stack
- .RunCoreAsync
- New visual work
- 20261205101138_UcpSessionsAndSettings.Designer.cs
- CancellationToken
- SettingsEndpoints.cs
- StoredTestRun
- critique.md
- Scan mode (approach C: auto-extract, then confirm descriptive language)
- ADR-0005: Platform performs payment; pending order first
- LayerDependencyTests.cs
- ShopStore
- Simplify the Design
- Hardening Dimensions
- Mobile Clients Support (PKCE exchange, device tokens)
- Canonical Contract (Ports)
- UcpIntegrator.MockShop.Store
- CartLine
- clarify.md
- Generate Combined Critique Report
- Nielsen's 10 Heuristics
- .CreateDb
- Theory
- onboard.md
- polish.md
- quieter.md
- Cognitive Load Assessment
- Init flow
- Contributing Guide
- HttpMessageView
- RefreshTokenStoreTests
- Common Cognitive Load Violations
- .Parse
- ShippingRuleSet
- FulfillmentMethod
- Shape
- .Success
- /complete Checkout Pipeline
- Product
- Stamp
- .AddConnectors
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
- CanonicalErrorCode
- .VerifyAsync
- ConnectorAuth
- Customer
- AgentSigner
- Impeccable Documenter
- authQueries.ts
- The Toolkit
- ObservabilityExtensions.cs
- Connector
- ConnectorPersistenceTests
- Scoring the report
- Admin console shell, sign-in and overview (Phase 1)
- CLAUDE.md
- Cart
- IOptions
- CheckoutSessionTests
- VersionRecord
- SecurityPolicy
- AdminAccountSeeder
- ProductView
- TestRunRecord
- ShopOptions
- UcpIntegrator.MockShop.Tests.csproj
- Mapping a store platform
- UcpIntegrator.Api.Endpoints.Connector.Contracts
- IServiceCollection
- FulfillmentDestination
- .Verify
- PostgresDatabase
- .Render
- UcpIntegrator.MockShop.Carts
- EmbeddedConnectorTemplates
- UcpIntegrator.Application.Ucp.Negotiation
- Handle `generate`
- .Assess
- Reader
- CheckoutRequest
- StoredTestRun
- SigningKeyProvider
- .For
- CatalogSearchRequest
- CurrentUser
- fixtures.ts
- Connector workspace (Phase 2)
- hasTextRows
- AggregateRootTests
- Fact
- TimeSpan
- ILogger
- prepare.py
- OperationContract
- UcpBuyer
- IEnumerable
- PiiProtector
- SecretErrors.cs
- StoreRecord
- EntityTypeBuilder
- scripts
- UcpPostalAddress
- IEndpointGroup
- i18n.ts
- Extract Flow
- PaymentInstrumentType
- AgentRecord
- iOS platform
- IdempotencyClaimOutcome
- .ToView
- VariantView
- FulfillmentMethodRequest
- UcpSchemas
- AgentApiKey
- RetentionPurgeService
- ADR-0011: Hand-written UCP wire models, checked against the vendored schemas
- .StartSession
- RulesRecord
- CanonicalProduct
- Operate mode depth (and Read notes)
- conformance/README.md
- run.sh
- ucp/README.md
- ucpintegration/README.md
- .Resolve
- KeyRecord
- UcpIntegrator.Api.Endpoints.Agents.Contracts
- typeset.md
- ConnectorRecord
- UcpIntegrator.Api.Ucp
- .From
- WebhookDispatcher
- RedisAgentRateLimiter
- main.tsx
- ConnectorManifest
- AccessRecord
- UcpContext
- ApiKeys
- Entity
- PriceRangeView
- Agents (Phase 4)
- Security (Phase 4)

## God Nodes (most connected - your core abstractions)
1. `Result` - 209 edges
2. `UcpIntegrator.BuildingBlocks.Results` - 134 edges
3. `ConnectorDefinition` - 68 edges
4. `UcpIntegrator.Domain.Connectors.Definitions` - 66 edges
5. `UcpIntegrator.Application.Abstractions.Messaging` - 65 edges
6. `UcpIntegrator.Application.Abstractions.Commerce.Models` - 60 edges
7. `react-i18next` - 58 edges
8. `UcpIntegrator.Application.Ucp.Models.Common` - 53 edges
9. `UcpIntegratorDbContext` - 50 edges
10. `CheckoutSession` - 47 edges

## Surprising Connections (you probably didn't know these)
- `Context` --references--> `IKeyVault`  [INFERRED]
  docs/adr/0012-agent-authentication.md → backend/ucp-integrator-api/src/Application/Abstractions/Security/IKeyVault.cs
- `Decision` --references--> `AgentAuthenticator`  [INFERRED]
  docs/adr/0012-agent-authentication.md → backend/ucp-integrator-api/src/Application/Agents/AgentAuthenticator.cs
- `Decision` --references--> `PiiProtector`  [INFERRED]
  docs/adr/0012-agent-authentication.md → backend/ucp-integrator-api/src/Infrastructure/Security/Pii/PiiProtector.cs
- `Consequences` --references--> `AgentSecurityTests`  [INFERRED]
  docs/adr/0012-agent-authentication.md → backend/ucp-integrator-api/tests/Api.EndToEndTests/Ucp/AgentSecurityTests.cs
- `Line breaks` --references--> `pretty()`  [INFERRED]
  .claude/skills/impeccable/reference/typeset.md → frontend/ucp-integrator-ui/src/features/connector/components/operations/TestPanel.tsx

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

## Communities (238 total, 31 thin omitted)

### Community 0 - "ADR Decision Process"
Cohesion: 0.20
Nodes (14): ADR-0001: Hybrid connector model behind a canonical contract, ADR-0002: Code adapters compiled into the image, ADR-0006: Saved-card human-not-present guardrails, ADR-0009: WooCommerce companion plugin (PHP), ADR-0010: Single-tenant deployment, VPS first; in-app monitoring, Audit Log, C# Code Adapters, ConnectorConfiguration Aggregate (Draft/Tested/Published) (+6 more)

### Community 1 - "Result"
Cohesion: 0.05
Nodes (37): FindCustomerByPhoneInput, CanonicalCustomer, ValidatingCommandHandler, ValidatingCommandHandler, DeleteSecretCommand, DeleteSecretCommandHandler, Result, Error (+29 more)

### Community 2 - "CI and Telemetry Pipeline"
Cohesion: 0.07
Nodes (34): PR Verification Checklist, CI backend job (dotnet restore/build/test), CI frontend job (typecheck/lint/format/test/e2e), CI images job (build-only, api + ui), Grafana datasource: Loki, Grafana datasource: Tempo (traces-to-logs), logs pipeline -> Loki OTLP, OTLP receiver (gRPC 4317 / HTTP 4318) (+26 more)

### Community 3 - "UCP Integrator Implementation Plan"
Cohesion: 0.16
Nodes (14): Backend Architecture Constitution, Modern C# Code Style, Repository Layout (backend/frontend/mobile/docs), Backend Testing Pyramid (xUnit/Moq/WireMock/Testcontainers), Frontend Architecture Constitution, ESLint Boundary Rules, Feature Public API (index.ts barrel), Mobile-First Responsive Design (+6 more)

### Community 4 - "AggregateRoot"
Cohesion: 0.25
Nodes (5): AggregateRoot, DomainEvents, IDomainEvent, OccurredAt, SampleEvent

### Community 5 - "package.json"
Cohesion: 0.08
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

### Community 9 - "UcpOptions"
Cohesion: 0.09
Nodes (18): IPlatformProfileFetcher, UcpNegotiator, UcpOptions, AllowInsecureProfileUrls, CartLifetime, CatalogCacheTtl, CheckoutLifetime, IdempotencyRetention (+10 more)

### Community 10 - "TS Node Compiler Options"
Cohesion: 0.11
Nodes (17): compilerOptions, allowImportingTsExtensions, erasableSyntaxOnly, lib, module, moduleDetection, noEmit, noFallthroughCasesInSwitch (+9 more)

### Community 11 - ".CreateAgentClient"
Cohesion: 0.13
Nodes (3): CatalogTests, CheckoutTests, DiscoveryTests

### Community 12 - "Auth and State Layers"
Cohesion: 0.19
Nodes (11): Auth Flows + OAuth (Google/Facebook), JWT Access + Rotating Refresh Tokens (reuse detection), Auth Feature + Protected Routes, Typed HTTP Client (shared/api), TanStack Query (server state), TanStack Router + Typed URL Search Params, Zod Validation at the Boundary, Zustand (global client state) (+3 more)

### Community 13 - "Solution and Domain Projects"
Cohesion: 0.13
Nodes (9): Microsoft.NET.Sdk, Microsoft.NET.Sdk, coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk (+1 more)

### Community 14 - "UcpIntegrator.Application.Abstractions.Commerce.Models"
Cohesion: 0.05
Nodes (38): CommercePorts, ICartPort, ICatalogPort, ICustomerPort, IFulfillmentPort, CatalogLookupInput, CatalogSearchInput, CreateCartInput (+30 more)

### Community 15 - "ICommandHandler"
Cohesion: 0.03
Nodes (109): CartRefInput, CartWorkflow, Now, Options, CancelCartCommand, CancelCartCommandHandler, CreateCartCommand, CreateCartCommandHandler (+101 more)

### Community 16 - "contract.zod.ts"
Cohesion: 0.03
Nodes (87): ConnectorTemplate, createConnector(), deleteSecret(), discardDraft(), fetchConnector(), fetchOperationContracts(), fetchSecrets(), fetchTemplates() (+79 more)

### Community 17 - "SecurityHeadersMiddleware"
Cohesion: 0.15
Nodes (4): EndpointExtensions, PresentationExtensions, SecurityHeadersMiddleware, UcpIntegrator.Api.Middleware

### Community 18 - "API Project Packages"
Cohesion: 0.17
Nodes (11): Microsoft.NET.Sdk.Web, Microsoft.AspNetCore.OpenApi, Microsoft.EntityFrameworkCore.Design, OpenTelemetry.Exporter.OpenTelemetryProtocol, OpenTelemetry.Extensions.Hosting, OpenTelemetry.Instrumentation.AspNetCore, OpenTelemetry.Instrumentation.Http, OpenTelemetry.Instrumentation.Runtime (+3 more)

### Community 19 - "Frontend Runtime Dependencies"
Cohesion: 0.13
Nodes (15): dependencies, @fontsource-variable/noto-sans, @fontsource-variable/noto-sans-georgian, @fontsource-variable/noto-sans-mono, @hookform/resolvers, i18next, lucide-react, react (+7 more)

### Community 20 - "API Launch Settings"
Cohesion: 0.20
Nodes (9): applicationUrl, commandName, environmentVariables, launchBrowser, launchUrl, ASPNETCORE_ENVIRONMENT, profiles, Api (+1 more)

### Community 22 - "Components"
Cohesion: 0.06
Nodes (30): Account Menu, Alert, Buttons, Colors, Components, Design System: UCP Integrator Console, Do:, Do's and Don'ts (+22 more)

### Community 23 - "UcpIntegrator.BuildingBlocks.Results"
Cohesion: 0.04
Nodes (27): ICommandHandler, CreateConnectorCommandValidator, Result, Value, CartErrors, CheckoutErrors, ShippingRuleErrors, StoreSettingsErrors (+19 more)

### Community 24 - "contract.zod.ts"
Cohesion: 0.06
Nodes (74): PageHeading(), ReadOnlyNote(), useCurrentAdmin(), useSecurityPolicy(), SecurityPage(), canManageSecurity(), BuyerFields, ContactRequirement (+66 more)

### Community 25 - "E2E Test Project"
Cohesion: 0.17
Nodes (11): coverlet.collector, FluentAssertions, Microsoft.AspNetCore.Mvc.Testing, Microsoft.NET.Test.Sdk, Testcontainers.PostgreSql, Testcontainers.Redis, WireMock.Net, xunit (+3 more)

### Community 26 - "Architecture Test Project"
Cohesion: 0.25
Nodes (7): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk, NetArchTest.Rules

### Community 27 - "CQRS and Persistence Patterns"
Cohesion: 0.29
Nodes (6): BuildingBlocks Shared Kernel, Dapper Read Persistence, EF Core Write Persistence, FluentValidation Pre-Handler Behavior, Repository Pattern + IUnitOfWork, Serilog Structured Logging

### Community 28 - "TimeProvider"
Cohesion: 0.06
Nodes (37): AgentAccess, AgentAuthMethod, ApiKey, None, Signature, IAgentDirectory, IAgentRateLimiter, IAgentReadService (+29 more)

### Community 29 - "Application Test Project"
Cohesion: 0.22
Nodes (8): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk, Microsoft.Extensions.DependencyInjection, Moq

### Community 30 - "Integration Test Project"
Cohesion: 0.20
Nodes (9): coverlet.collector, FluentAssertions, Microsoft.NET.Test.Sdk, Testcontainers.PostgreSql, Testcontainers.Redis, WireMock.Net, xunit, xunit.runner.visualstudio (+1 more)

### Community 31 - "JsonNode"
Cohesion: 0.11
Nodes (9): ProfileKeys, ResponseMapper, JsonPathQuery, ScriptValues, TemplateOutput, TemplateScope, Empty, RecordedExchanges (+1 more)

### Community 32 - "Application/Infra Projects"
Cohesion: 0.33
Nodes (5): Microsoft.NET.Sdk, FluentValidation, FluentValidation.DependencyInjectionExtensions, Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.Options

### Community 33 - "router.tsx"
Cohesion: 0.07
Nodes (43): App(), Providers(), queryClient, agentRoute, agentsRoute, changePasswordRoute, connectorRoute, fulfillmentRoute (+35 more)

### Community 34 - "live-browser.js"
Cohesion: 0.03
Nodes (143): absolutizeUrls(), addManualContextText(), applyGlobalBarLabelState(), applyOriginalAttrsToSvelteAnchor(), applyPlaceholderSizingStyles(), bindEditBadgeProxy(), bufferToBase64(), buildCollapsible() (+135 more)

### Community 35 - "Prettier Config"
Cohesion: 0.40
Nodes (4): printWidth, semi, singleQuote, trailingComma

### Community 36 - "Error"
Cohesion: 0.11
Nodes (12): UcpErrors, Error, ErrorType, Conflict, Failure, NotFound, Unauthorized, Validation (+4 more)

### Community 37 - "Metrics to Prometheus"
Cohesion: 0.50
Nodes (4): Grafana datasource: Prometheus (default), metrics pipeline -> Prometheus remote write, grafana service, prometheus service

### Community 38 - "connectorFixtures.ts"
Cohesion: 0.17
Nodes (13): run(), at(), connector, contracts, definition(), errors, manifest, money (+5 more)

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
Cohesion: 0.05
Nodes (19): ChangePasswordRequest, LoginRequest, AuthErrors, ChangePasswordCommandValidator, UcpIntegrator.Application.Abstractions.Idempotency, UcpIntegrator.Application.Auth.Commands.ChangePassword, UcpIntegrator.Api.Endpoints.Auth.Contracts, UcpIntegrator.Application.Auth.Commands.Logout (+11 more)

### Community 49 - "ConnectorPage.tsx"
Cohesion: 0.05
Nodes (95): CodeArea(), CodeAreaProps, CodeInput(), CodeInputProps, KeyValueEditor(), KeyValueEditorProps, Labelled(), LabelledProps (+87 more)

### Community 50 - "initPageChat"
Cohesion: 0.07
Nodes (56): agentHasWorkInFlight(), armPageChatForTyping(), attachSteerFocusDebug(), attachSteerFocusGuard(), buildSteerProcessingDots(), buildSteerQueueHint(), clearSteerAwaitTimer(), clearSteerFocusRecoverTimer() (+48 more)

### Community 51 - "actOnAgentTarget"
Cohesion: 0.17
Nodes (27): clearStoredManualApplyState(), fetchPendingCount(), handleManualEditActivity(), hidePendingApplyDock(), manualApplyLoadingText(), manualApplyStateKey(), manualEditEventForCurrentPage(), numberOrNull() (+19 more)

### Community 52 - "applyEditing"
Cohesion: 0.09
Nodes (38): abandonForeignSession(), abandonSupersededGo(), applyEditing(), buildLocatorForLeaf(), collectEditableTextRows(), visit(), copyEditContainerContext(), copyEditLeafContext() (+30 more)

### Community 53 - "PolicySheet.tsx"
Cohesion: 0.09
Nodes (40): fetchSecurityPolicy(), fetchSigningKeys(), NewAgentStatus, revokeSigningKey(), rotateSigningKey(), saveSecurityPolicy(), SecurityPolicy, SecurityPolicyInput (+32 more)

### Community 54 - "UcpIntegratorDbContext"
Cohesion: 0.13
Nodes (12): UcpIntegratorDbContext, Agents, CartSessions, CheckoutSessions, Connectors, RefreshTokens, SecurityPolicies, ShippingRuleSets (+4 more)

### Community 55 - "Task"
Cohesion: 0.06
Nodes (34): AuthSessionResponse, AdminAccount, IAccessTokenIssuer, ICurrentUser, Id, IIdentityService, IRefreshTokenStore, IssuedToken (+26 more)

### Community 56 - "mountSvelteComponentVariant"
Cohesion: 0.18
Nodes (17): acceptedDomAlreadyClean(), clearHandledWrapperReloadStamp(), commitAcceptedSvelteComponentToDom(), commitAcceptedVariantToDom(), deferredRecoverySuperseded(), ensureAcceptedDomClean(), findAcceptedRuntimeWrappers(), handledWrapperReloadKey() (+9 more)

### Community 57 - "MappingEditor.tsx"
Cohesion: 0.10
Nodes (38): Create or replace the visual world, New visual work: create or replace the visual world, countMapped(), MappingEditor(), pick(), MappingEditorProps, MappingRow(), MappingRowProps (+30 more)

### Community 58 - "live.md"
Cohesion: 0.06
Nodes (34): Apply at system scale, Audit before choosing, Choose a strategy, Contrast and perception, Live-mode signature params, Verify, Visitor mode, Step 1: Parse the request (+26 more)

### Community 59 - "UcpIntegrator.Domain.Connectors.Definitions"
Cohesion: 0.04
Nodes (24): ConnectorUseCaseErrors, OperationKeys, ConnectorHttp, RequestBuilderTests, UcpIntegrator.Infrastructure.IntegrationTests.Connectors.Engine, UcpIntegrator.Infrastructure.Connectors.Declarative.Requests, UcpIntegrator.Domain.Connectors.Operations, UcpIntegrator.Domain.UnitTests.Connectors (+16 more)

### Community 60 - "PlatformProfileFetcherTests"
Cohesion: 0.25
Nodes (3): RecordedShop, Url, PlatformProfileFetcherTests

### Community 61 - "UcpIntegrator.Domain.Agents"
Cohesion: 0.03
Nodes (44): UpdateSecurityPolicyRequest, ChangeAgentStatusCommandValidator, IssueApiKeyCommand, IssueApiKeyCommandValidator, RegisterAgentCommand, RegisterAgentCommandValidator, UpdateAgentCommandValidator, LoginCommandValidator (+36 more)

### Community 62 - "Responsive Design"
Cohesion: 0.08
Nodes (25): Assess Adaptation Challenge, Breakpoints: Content-Driven, Content Adaptation, Desktop Adaptation (Mobile → Desktop), Detect Input Method, Not Just Screen Size, Email Adaptation (Web → Email), Implement Adaptations, Layout Adaptation Patterns (+17 more)

### Community 63 - "agentsApi.ts"
Cohesion: 0.08
Nodes (69): Alert(), Button(), ButtonProps, Variant, variants, ConfirmButton(), ConfirmButtonProps, PasswordFieldProps (+61 more)

### Community 64 - "typeset.md"
Cohesion: 0.05
Nodes (37): Adaptation Strategies, Assess Adaptation Challenge, Implement & Verify, Orientation & foldables, Phone → Tablet (iPad / large screens), Platform → platform (iOS ↔ Android), Web → native (porting a website or web app), Android platform (+29 more)

### Community 65 - "SKILL.md"
Cohesion: 0.07
Nodes (25): Before you finish, Scope is sovereign, The amplification, The skeleton test, Why it reads flat, Craft floor, Refuse, Verify (+17 more)

### Community 66 - "system_net"
Cohesion: 0.09
Nodes (13): ApiTestGroup, CartTests, SecuredUcpApiFactory, OpenToUnsignedAgents, SecuredUcpApiTestGroup, UcpApiTestGroup, PostgresTestGroup, UcpIntegrator.Api.EndToEndTests.Infrastructure (+5 more)

### Community 67 - "createLiveBrowserDomHelpers"
Cohesion: 0.16
Nodes (15): createLiveBrowserDomHelpers(), activeElementDeep(), cloneWithoutChrome(), copyTextViaSelection(), cssId(), liveUiRoot(), makeFrozenAnchor(), raiseHitModal() (+7 more)

### Community 68 - "UcpIntegrator.Application.Abstractions.Commerce.Models"
Cohesion: 0.04
Nodes (19): SavedPaymentToken, CheckoutPaths, CheckoutStatusNames, UcpSeverity, UcpErrorCodes, UcpIntegrator.Application.Abstractions.Commerce, UcpIntegrator.Application.Ucp.Mapping, UcpIntegrator.Application.Ucp.Shopping (+11 more)

### Community 69 - "animate.md"
Cohesion: 0.09
Nodes (20): Accessibility and control, Choose material by meaning, Find the job, Hover, Implement to the runtime, Set the motion thesis, Timing and easing, Verify (+12 more)

### Community 70 - ".HandleAsync"
Cohesion: 0.06
Nodes (43): AgentEndpoints, IConnectorReadService, IConnectorTemplates, IQueryHandler, IUnitOfWork, GetAgentQuery, GetAgentQueryHandler, CreateConnectorCommand (+35 more)

### Community 71 - "Impeccable Asset Producer"
Cohesion: 0.10
Nodes (18): Core Rule, Decision Comps, Impeccable Asset Producer, Input Contract, Output Contract, Review handoff, The job, Act on the receipt (+10 more)

### Community 72 - "IReadOnlyList"
Cohesion: 0.06
Nodes (39): ApplyDiscountCodesInput, CartLineInput, SelectFulfillmentOptionInput, SetCartLinesInput, AppliedDiscount, CanonicalAddress, CanonicalCart, FulfillmentOption (+31 more)

### Community 73 - "createLiveBrowserSessionState"
Cohesion: 0.19
Nodes (17): createLiveBrowserSessionState(), clearHandled(), clearScrollY(), clearSession(), isHandled(), loadSession(), markHandled(), nextCheckpointRevision() (+9 more)

### Community 74 - "captureElementToBlob"
Cohesion: 0.09
Nodes (34): applyPlaceholderDimensions(), averageRgb01(), beginEditPin(), buildAnnotationsForCapture(), buildPinElement(), cancelEditingPin(), captureElementFromRenderedAncestor(), captureElementToBlob() (+26 more)

### Community 75 - "UcpIntegrator.Application.Abstractions.Security"
Cohesion: 0.05
Nodes (23): AdminClaims, AdminRoles, All, UcpTime, SecurityServiceCollectionExtensions, UcpIntegrator.Domain.SigningKeys, UcpIntegrator.Domain.UnitTests.SigningKeys, UcpIntegrator.Infrastructure.IntegrationTests.Identity (+15 more)

### Community 76 - "ApiFactory"
Cohesion: 0.08
Nodes (9): ForcedPasswordChangeTests, LoginTests, SessionTests, ApiFactory, Shop, ProfileBody, SessionBody, LivenessProbeTests (+1 more)

### Community 77 - "ConnectorDefinition"
Cohesion: 0.08
Nodes (22): HttpExchange, HttpRequestRecord, HttpResponseRecord, ISampleInputRenderer, OperationExecution, Succeeded, RunTestCommand, TestRunner (+14 more)

### Community 78 - "Generate Report"
Cohesion: 0.12
Nodes (15): 1. Accessibility (A11y), 2. Performance, 3. Theming, 4. Responsive Design, 5. Implementation Integrity (CRITICAL), Audit Health Score, Detailed Findings by Severity, Diagnostic Scan (+7 more)

### Community 79 - "resumeSession"
Cohesion: 0.09
Nodes (41): applySavedSessionMeta(), captureAndEmit(), checkpointPayload(), clampVariantIndex(), clearHandled(), compileShader(), elementMatchesOriginalMarkup(), enterRecoveryWaitingForAnchor() (+33 more)

### Community 80 - "new-work.md"
Cohesion: 0.05
Nodes (30): Impeccable Documenter, Input Contract, Output Contract, Workflow, Checks, in order, Disposition, Impeccable Finish Reviewer, Input Contract (+22 more)

### Community 81 - "One-Command docker-compose Local Stack"
Cohesion: 0.14
Nodes (11): Authorization: Roles + Scopes + Resource-based, Containerization & GitHub Actions CI/CD, CORS, Transport & OWASP Hardening, IEventBus / IMessagePublisher (RabbitMQ), One-Command docker-compose Local Stack, OpenTelemetry -> Grafana Stack, Worker Service Project, Frontend as Compose Service (port 5173, VITE_API_URL) (+3 more)

### Community 82 - ".RunCoreAsync"
Cohesion: 0.19
Nodes (5): UcpHttpResponse, UcpPipeline, UcpProtocolErrors, UcpRoute, UcpProtocolError

### Community 83 - "New visual work"
Cohesion: 0.14
Nodes (14): 1. Decide what is already true, 2. Ask what will change the work, 3. Choose the right amount of invention, 4. Commit the world, 5. Record the decision, 6. Build with full commitment, 7. Inspect and finish, Both paths (+6 more)

### Community 84 - "20261205101138_UcpSessionsAndSettings.Designer.cs"
Cohesion: 0.12
Nodes (6): InitialAdminIdentity, ConnectorsAndVault, UcpSessionsAndSettings, AgentSecurity, UcpIntegratorDbContextModelSnapshot, UcpIntegrator.Infrastructure.Persistence.Migrations

### Community 85 - "CancellationToken"
Cohesion: 0.05
Nodes (37): IIdempotencyStore, GeneratedSigningKey, IKeyVault, ISigningKeyMaterial, SecretMetadata, SetSecretCommand, SetSecretCommandHandler, ListSecretsQuery (+29 more)

### Community 86 - "SettingsEndpoints.cs"
Cohesion: 0.05
Nodes (24): AuthorizationPolicies, RateLimitPolicies, SetSecretRequest, SaveShippingRulesRequest, UpdateStoreSettingsRequest, SecurityExtensions, UcpIntegrator.Application.Store.Dtos, UcpIntegrator.Api.Endpoints.Secrets (+16 more)

### Community 87 - "StoredTestRun"
Cohesion: 0.18
Nodes (10): RefreshToken, ConsumedAt, CreatedAt, ExpiresAt, FamilyId, Id, RevokedAt, TokenHash (+2 more)

### Community 88 - "critique.md"
Cohesion: 0.15
Nodes (12): Action Summary, Ask the User, Assessment A: Design Review, Assessment B: Detector + Browser Evidence, Assessment Orchestration, Deliver the Report, Hard Invariants, Persist the Snapshot (+4 more)

### Community 89 - "Scan mode (approach C: auto-extract, then confirm descriptive language)"
Cohesion: 0.08
Nodes (23): Component translation rules, Narrative mapping, Pitfalls, Scan mode (approach C: auto-extract, then confirm descriptive language), Schema, Seed mode, Step 1: Find the design assets, Step 1: Route through new-work's workshop (+15 more)

### Community 90 - "ADR-0005: Platform performs payment; pending order first"
Cohesion: 0.27
Nodes (13): ADR-0005: Platform performs payment; pending order first, ADR-0008: Identity linking via hosted OAuth server + SMS OTP, Brevo Transactional SMS Adapter, Cash on Delivery (path c), Hosted Page Payment (path a), ICustomerPort, IPaymentPort, ISmsSender (+5 more)

### Community 92 - "ShopStore"
Cohesion: 0.11
Nodes (15): Order, CreatedAt, Currency, CustomerId, Id, Items, PaymentMethod, Status (+7 more)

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

### Community 99 - "CartLine"
Cohesion: 0.22
Nodes (5): CartLine, ItemReference, LineItemMapping, UcpItem, UcpLineItem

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
Cohesion: 0.15
Nodes (10): KeyVaultServiceCollectionExtensions, LocalKeyVault, VaultSecret, Ciphertext, Name, Nonce, Tag, UpdatedAt (+2 more)

### Community 104 - "Theory"
Cohesion: 0.11
Nodes (5): UcpAgentHeader, OutboundUrlPolicy, AuthorityBindingTests, UcpAgentHeaderTests, OutboundGuardTests

### Community 105 - "onboard.md"
Cohesion: 0.09
Nodes (22): Assess Onboarding Needs, Context Over Ceremony, Contextual Help, Design Onboarding Experiences, Documentation & Help, Empty State Design, Feature Discovery & Adoption, Guided Tours & Walkthroughs (+14 more)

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
Cohesion: 0.15
Nodes (11): Craft (deprecated alias), Completion gate, Init flow, Step 1: Load current state, Step 2: Explore the project, Step 3: Interview for product truth, Step 4: Write PRODUCT.md, Step 5: Record workflow defaults (+3 more)

### Community 110 - "Contributing Guide"
Cohesion: 0.20
Nodes (9): CI Gates (backend, frontend, images), Contributing Guide, Conventional Commits, Admin Auth (Identity, JWT, roles Admin/Integrator/Viewer), Admin UI (React 19, en/ka), impeccable skill (UI workflow), ucp-integrator-mock-shop, Phased Delivery (Phase 0-11) (+1 more)

### Community 111 - "HttpMessageView"
Cohesion: 0.08
Nodes (20): SfItem, InnerList, Text, StructuredFields, HttpMessageView, Authority, Body, HasBody (+12 more)

### Community 112 - "RefreshTokenStoreTests"
Cohesion: 0.12
Nodes (12): Redeemed, RefreshTokenRedemption, Rejected, Reused, JwtOptions, AccessTokenLifetime, Audience, Issuer (+4 more)

### Community 113 - "Common Cognitive Load Violations"
Cohesion: 0.22
Nodes (9): 1. The Wall of Options, 2. The Memory Bridge, 3. The Hidden Navigation, 4. The Jargon Barrier, 5. The Visual Noise Floor, 6. The Inconsistent Pattern, 7. The Multi-Task Demand, 8. The Context Switch (+1 more)

### Community 114 - ".Parse"
Cohesion: 0.13
Nodes (3): AuthorityBinding, PlatformProfile, CapabilityNegotiatorTests

### Community 115 - "ShippingRuleSet"
Cohesion: 0.05
Nodes (37): IActiveConnector, ISettingsReadService, SaveShippingRulesCommand, SaveShippingRulesCommandHandler, ShippingRateDto, ShippingRulesDto, GetShippingRulesQuery, GetShippingRulesQueryHandler (+29 more)

### Community 116 - "FulfillmentMethod"
Cohesion: 0.25
Nodes (7): FulfillmentMethod, Destinations, Groups, Id, LineItemIds, SelectedDestinationId, Type

### Community 117 - "Shape"
Cohesion: 0.22
Nodes (8): Cadence, Confirm and stop, Phase 1: Discovery interview, Phase 2: Resolve the design direction, Phase 3: Write the brief, Round 1: purpose, people, and outcome, Round 2: material, behavior, and boundaries, Shape

### Community 118 - ".Success"
Cohesion: 0.13
Nodes (9): RequestAuthenticator, SecretRedactor, OperationExecutor, OutboundOptions, AllowPrivateNetworks, MaxResponseBytes, TraceBodyBytes, PreparedRequest (+1 more)

### Community 119 - "/complete Checkout Pipeline"
Cohesion: 0.42
Nodes (9): ADR-0003: Platform is source of truth; thin session, ADR-0004: AP2 mandate verification and cart re-validation on /complete, AP2 v0.2 Mandate, CheckoutSession (thin session record), /complete Checkout Pipeline, ICartPort, Idempotency-Key handling (Redis), mandate_scope_mismatch error (+1 more)

### Community 120 - "Product"
Cohesion: 0.11
Nodes (11): CatalogSeed, Product, Category, Description, Id, Names, Price, RegularPrice (+3 more)

### Community 121 - "Stamp"
Cohesion: 0.22
Nodes (15): Stamp(), StampProps, StampTone, tones, useConnectorMutation(), useDiscardDraft(), usePublish(), useRollBack() (+7 more)

### Community 122 - ".AddConnectors"
Cohesion: 0.18
Nodes (9): ITestRunStore, OperationTestResult, TestRun, TestRunKind, Full, Operation, ConnectorServiceCollectionExtensions, TestRunStore (+1 more)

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
Cohesion: 0.17
Nodes (11): Microsoft.NET.Sdk, BouncyCastle.Cryptography, Dapper, EFCore.NamingConventions, JsonPath.Net, Microsoft.AspNetCore.Authentication.JwtBearer, Microsoft.AspNetCore.Identity.EntityFrameworkCore, Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore (+3 more)

### Community 128 - ".Bind"
Cohesion: 0.10
Nodes (8): CanonicalJson, Options, LenientStringConverter, UcpJson, Options, ConnectorJson, Options, CanonicalJsonTests

### Community 129 - "microsoft_entityframeworkcore"
Cohesion: 0.06
Nodes (20): CartSessionStatus, Active, Canceled, ProfileFetchLimits, UcpServiceCollectionExtensions, UcpIntegrator.Infrastructure.Persistence.Configurations, UcpIntegrator.Domain.UnitTests.Carts, UcpIntegrator.Infrastructure.Connectors (+12 more)

### Community 130 - "Impeccable Finish Reviewer"
Cohesion: 0.29
Nodes (6): Checks, in order, Disposition, Impeccable Finish Reviewer, Input Contract, Output Contract, Verdict Pass

### Community 131 - "Impeccable Manual Edit Applier"
Cohesion: 0.29
Nodes (6): Checks, Entry Atomicity, Impeccable Manual Edit Applier, Input Contract, Output Contract, Workflow

### Community 132 - "JsonObject"
Cohesion: 0.13
Nodes (5): JwkThumbprint, ConnectorLifecycleTests, AuthClientExtensions, UcpJsonClient, ShopApiTests

### Community 133 - "Impeccable Manual Edit Applier"
Cohesion: 0.29
Nodes (6): Checks, Entry Atomicity, Impeccable Manual Edit Applier, Input Contract, Output Contract, Workflow

### Community 134 - "live-browser-ignores.js"
Cohesion: 0.52
Nodes (6): globToRegex(), matchesScope(), normalizeIgnoreRule(), normalizeIgnoreValue(), pageCandidates(), resolveDetectIgnores()

### Community 135 - "OrderStatus"
Cohesion: 0.09
Nodes (18): FulfillmentKind, Pickup, Shipping, OrderStatus, Cancelled, Completed, Failed, OnHold (+10 more)

### Community 136 - "Impeccable Motion Reviewer"
Cohesion: 0.33
Nodes (5): Checks, in order, Impeccable Motion Reviewer, Input Contract, Output Contract, Verdict Pass

### Community 137 - "CanonicalErrorCode"
Cohesion: 0.05
Nodes (37): PlatformErrorCodes, FailureStage, Configuration, Contract, Input, Mapping, Platform, Request (+29 more)

### Community 138 - ".VerifyAsync"
Cohesion: 0.09
Nodes (18): SignatureOutcome, Failed, NotSigned, Verified, SignatureVerification, Error, KeyId, NotSigned (+10 more)

### Community 139 - "ConnectorAuth"
Cohesion: 0.06
Nodes (24): AuthScheme, ApiKey, Basic, Hmac, None, OAuth2ClientCredentials, ConnectorAuth, ClientId (+16 more)

### Community 140 - "Customer"
Cohesion: 0.12
Nodes (10): Customer, Addresses, Cards, Email, Id, Name, Phone, CustomerSeed (+2 more)

### Community 141 - "AgentSigner"
Cohesion: 0.10
Nodes (12): AgentProfiles, AgentSecurityTests, AgentSigner, Jwk, KeyId, SettingsTests, UcpApiFactory, Agents (+4 more)

### Community 142 - "Impeccable Documenter"
Cohesion: 0.40
Nodes (4): Impeccable Documenter, Input Contract, Output Contract, Workflow

### Community 143 - "authQueries.ts"
Cohesion: 0.05
Nodes (73): PasswordField(), agent, gateway(), key, renderAgent(), partner, waitingAgent, agentSummary() (+65 more)

### Community 144 - "The Toolkit"
Cohesion: 0.10
Nodes (20): Animate complex properties, Assess What "Extraordinary" Means Here, For data-heavy interfaces, For functional UI, For performance-critical UI, For visual/marketing surfaces, Implement with Discipline, Interact with the device (+12 more)

### Community 146 - "Connector"
Cohesion: 0.07
Nodes (23): Connector, ActiveVersion, ActiveVersionNumber, CreatedAt, Name, OpenDraft, Revision, Versions (+15 more)

### Community 147 - "ConnectorPersistenceTests"
Cohesion: 0.32
Nodes (3): ConnectorRepository, UnitOfWork, ConnectorPersistenceTests

### Community 148 - "Scoring the report"
Cohesion: 0.50
Nodes (4): Issue Severity (P0–P3), Reference Material, Score Summary, Scoring the report

### Community 151 - "Cart"
Cohesion: 0.16
Nodes (14): Cart, Coupons, Currency, Customer, Items, ShippingAddress, ShippingMethodId, Token (+6 more)

### Community 154 - "VersionRecord"
Cohesion: 0.08
Nodes (19): ConnectorRow, VersionRow, VersionSummaryDto, ConnectorVersionStatus, Draft, Published, Tested, VersionRecord (+11 more)

### Community 155 - "SecurityPolicy"
Cohesion: 0.09
Nodes (21): ISecurityPolicySource, SecurityPolicySnapshot, UpdateSecurityPolicyCommand, UpdateSecurityPolicyCommandHandler, SecurityPolicyDto, GetSecurityPolicyQuery, GetSecurityPolicyQueryHandler, ISecurityPolicyRepository (+13 more)

### Community 156 - "AdminAccountSeeder"
Cohesion: 0.11
Nodes (7): AdminUser, MustChangePassword, AdminAccountSeeder, BootstrapAdminOptions, Email, Password, IdentityTableNames

### Community 157 - "ProductView"
Cohesion: 0.15
Nodes (11): CategoryView, ProductView, Categories, Description, Id, ListPriceRange, Media, PriceRange (+3 more)

### Community 158 - "TestRunRecord"
Cohesion: 0.20
Nodes (10): TestRunRecord, DefinitionRevision, FinishedAt, Id, Kind, Passed, Results, StartedAt (+2 more)

### Community 159 - "ShopOptions"
Cohesion: 0.17
Nodes (9): ApiKeyFilter, ShopOptions, ApiKey, PublicBaseUrl, Webhooks, ShopServiceCollectionExtensions, WebhookOptions, Secret (+1 more)

### Community 160 - "UcpIntegrator.MockShop.Tests.csproj"
Cohesion: 0.20
Nodes (8): Microsoft.NET.Sdk.Web, coverlet.collector, FluentAssertions, Microsoft.AspNetCore.Mvc.Testing, Microsoft.NET.Test.Sdk, xunit, xunit.runner.visualstudio, Microsoft.NET.Sdk

### Community 161 - "Mapping a store platform"
Cohesion: 0.20
Nodes (9): Credentials, Error rules, Lifecycle, Mapping a store platform, Outbound safety, Response mapping, Templates, The definition (+1 more)

### Community 162 - "UcpIntegrator.Api.Endpoints.Connector.Contracts"
Cohesion: 0.22
Nodes (5): CreateConnectorRequest, RunTestRequest, SaveDraftRequest, StartDraftRequest, UcpIntegrator.Api.Endpoints.Connector.Contracts

### Community 163 - "IServiceCollection"
Cohesion: 0.09
Nodes (8): AuthRateLimitOptions, PermitLimit, Window, BearerSecuritySchemeTransformer, DependencyInjection, DependencyInjection, DatabaseOptions, MigrateOnStartup

### Community 164 - "FulfillmentDestination"
Cohesion: 0.12
Nodes (16): FulfillmentDestination, Address, AddressCountry, AddressLocality, AddressRegion, District, ExtendedAddress, FirstName (+8 more)

### Community 165 - ".Verify"
Cohesion: 0.12
Nodes (10): IJwkSignatureVerifier, JwkVerification, Invalid, Unsupported, Valid, ContentDigest, JwkSignatureVerifier, ContentDigestTests (+2 more)

### Community 166 - "PostgresDatabase"
Cohesion: 0.13
Nodes (5): DapperConventions, DateTimeOffsetHandler, PostgresDatabase, DataSource, RetentionPurgeTests

### Community 168 - "UcpIntegrator.MockShop.Carts"
Cohesion: 0.12
Nodes (10): AppliedCoupon, CartEndpoints, CartItemRequest, CartItems, CouponCodes, NewCart, ShippingChoice, CartTotals (+2 more)

### Community 169 - "EmbeddedConnectorTemplates"
Cohesion: 0.23
Nodes (5): ConnectorTemplate, ConnectorTemplateOptions, MockShopBaseUrl, EmbeddedConnectorTemplates, TemplateFile

### Community 170 - "UcpIntegrator.Application.Ucp.Negotiation"
Cohesion: 0.05
Nodes (22): CapabilityNegotiator, UcpTestSessions, UcpIntegrator.Application.Ucp.Negotiation, UcpIntegrator.Application.Carts.Queries.GetCart, UcpIntegrator.Application.Ucp.Models.Profile, UcpIntegrator.Application.Catalog.Queries.GetProduct, UcpIntegrator.Application.Checkout.Commands.UpdateCheckout, UcpIntegrator.Api.Endpoints.Ucp (+14 more)

### Community 171 - "Handle `generate`"
Cohesion: 0.12
Nodes (16): 1. Read the screenshot (if present), 2. Wrap the element, 3. Load the action's reference, 4. Plan three variants: identity first, then mode, then axes, 5. Apply the freeform prompt (if present), 6. Deliver variants, 7. Parameters (composition-sized, 0-4 per variant), 8. Signal done (+8 more)

### Community 172 - ".Assess"
Cohesion: 0.19
Nodes (9): BuyerIdentity, CheckoutStatus, Canceled, Completed, CompleteInProgress, Incomplete, ReadyForComplete, RequiresEscalation (+1 more)

### Community 173 - "Reader"
Cohesion: 0.15
Nodes (5): SfToken, Reader, AtEnd, Peek, StructuredFieldsTests

### Community 174 - "CheckoutRequest"
Cohesion: 0.18
Nodes (9): CheckoutRequest, Buyer, CartId, Context, Discounts, Fulfillment, LineItems, UcpItemRequest (+1 more)

### Community 175 - "StoredTestRun"
Cohesion: 0.15
Nodes (12): StoredTestRun, DefinitionRevision, FinishedAt, Id, Kind, OperationKeys, Passed, Results (+4 more)

### Community 176 - "SigningKeyProvider"
Cohesion: 0.13
Nodes (8): IActiveSigningKey, KeyId, ISigningKeyProvider, ResponseSigner, ActiveKey, KeyId, Loaded, SigningKeyProvider

### Community 177 - ".For"
Cohesion: 0.07
Nodes (23): CapabilityDeclaration, ExtendsOnWire, IsExtension, ProfileMetadata, ServiceDeclaration, BusinessCapabilities, BusinessProfileBuilder, Capabilities (+15 more)

### Community 178 - "CatalogSearchRequest"
Cohesion: 0.18
Nodes (8): CatalogSearchFilters, PriceFilter, CatalogSearchRequest, Context, Filters, Pagination, Query, PaginationRequest

### Community 180 - "CurrentUser"
Cohesion: 0.14
Nodes (4): CurrentUser, Id, ProbeEndpoints, UcpIntegrator.Api.Endpoints

### Community 181 - "fixtures.ts"
Cohesion: 0.16
Nodes (12): admin, mockGateway(), session(), signIn(), agents, daysFromNow(), keys, mockSecurity() (+4 more)

### Community 184 - "AggregateRootTests"
Cohesion: 0.25
Nodes (4): AggregateRootTests, OtherAggregate, SampleAggregate, UcpIntegrator.Domain.UnitTests.BuildingBlocks

### Community 185 - "Fact"
Cohesion: 0.05
Nodes (19): OperationDefinition, Body, Errors, Headers, Method, Path, Query, Response (+11 more)

### Community 186 - "TimeSpan"
Cohesion: 0.10
Nodes (13): ICacheStore, IdempotencyClaim, StoredResponse, RedisCacheStore, RedisHealthCheck, RedisOptions, ConnectionString, KeyPrefix (+5 more)

### Community 187 - "ILogger"
Cohesion: 0.15
Nodes (3): GlobalExceptionHandler, UcpResponseLog, IdentityService

### Community 188 - "prepare.py"
Cohesion: 0.21
Nodes (5): call(), main(), open_to_unsigned_agents(), parse(), wait_until_healthy()

### Community 189 - "OperationContract"
Cohesion: 0.07
Nodes (19): OperationContract, Key, ResultName, OperationContracts, All, CommercePort, Cart, Catalog (+11 more)

### Community 190 - "UcpBuyer"
Cohesion: 0.15
Nodes (9): AddressMapping, BuyerMapping, UcpBuyer, Email, FirstName, LastName, PassportNo, PersonalId (+1 more)

### Community 191 - "IEnumerable"
Cohesion: 0.08
Nodes (18): IDefinitionSyntaxChecker, MappingContractChecker, DefinitionPointer, DefinitionProblem, DefinitionRules, FieldMapping, Fields, Items (+10 more)

### Community 192 - "PiiProtector"
Cohesion: 0.11
Nodes (15): KeyVaultOptions, MasterKey, PiiProtector, HostingEnvironment, ApplicationName, ContentRootFileProvider, ContentRootPath, EnvironmentName (+7 more)

### Community 193 - "SecretErrors.cs"
Cohesion: 0.25
Nodes (3): SecretErrors, SecretNameRules, UcpIntegrator.Application.Secrets

### Community 194 - "StoreRecord"
Cohesion: 0.17
Nodes (12): StoreRecord, Currency, Name, PrivacyUrl, RequireContact, RequireDistrict, RequireFullName, RequireLandmark (+4 more)

### Community 195 - "EntityTypeBuilder"
Cohesion: 0.23
Nodes (5): CartSessionConfiguration, SecurityPolicyConfiguration, SigningKeyConfiguration, StoreSettingsConfiguration, VaultSecretConfiguration

### Community 196 - "scripts"
Cohesion: 0.17
Nodes (12): scripts, api:generate, build, dev, e2e, format, format:check, lint (+4 more)

### Community 197 - "UcpPostalAddress"
Cohesion: 0.15
Nodes (12): UcpPostalAddress, AddressCountry, AddressLocality, AddressRegion, District, ExtendedAddress, FirstName, Landmark (+4 more)

### Community 198 - "IEndpointGroup"
Cohesion: 0.22
Nodes (8): AuthEndpoints, ConnectorEndpoints, IEndpointGroup, SecretEndpoints, SecurityEndpoints, SettingsEndpoints, UcpEndpoints, WellKnownEndpoints

### Community 199 - "i18n.ts"
Cohesion: 0.22
Nodes (7): i18n, initialLocale(), isLocale(), Locale, supportedLocales, keysOf(), i18next

### Community 200 - "Extract Flow"
Cohesion: 0.25
Nodes (7): Extract Flow, Step 1: Discover the Design System, Step 2: Identify Patterns, Step 3: Plan Extraction, Step 4: Extract & Enrich, Step 5: Migrate, Step 6: Document

### Community 201 - "PaymentInstrumentType"
Cohesion: 0.29
Nodes (5): PaymentInstrument, PaymentInstrumentType, CashOnDelivery, HostedPage, WalletToken

### Community 202 - "AgentRecord"
Cohesion: 0.15
Nodes (13): AgentRecord, ActiveApiKeys, CreatedAt, Id, LastAuthMethod, LastSeenAt, Name, ProfileUrl (+5 more)

### Community 203 - "iOS platform"
Cohesion: 0.12
Nodes (16): Audit Health Score, Detailed Findings by Severity, Executive Summary, Generate Report, Patterns & Systemic Issues, Platform Conformance Verdict, Positive Findings, Color & materials (+8 more)

### Community 204 - "IdempotencyClaimOutcome"
Cohesion: 0.29
Nodes (6): IdempotencyClaimOutcome, Claimed, InProgress, PayloadMismatch, Replay, StoreUnavailable

### Community 205 - ".ToView"
Cohesion: 0.28
Nodes (4): ProductMapping, AvailabilityView, DescriptionView, MediaView

### Community 206 - "VariantView"
Cohesion: 0.18
Nodes (10): VariantView, Availability, Description, Id, Inputs, ListPrice, Media, Price (+2 more)

### Community 207 - "FulfillmentMethodRequest"
Cohesion: 0.15
Nodes (10): FulfillmentGroupRequest, FulfillmentMethodRequest, Destinations, Groups, Id, SelectedDestinationId, Type, FulfillmentRequest (+2 more)

### Community 209 - "AgentApiKey"
Cohesion: 0.18
Nodes (9): AgentApiKey, AgentId, CreatedAt, Hash, IsActive, Label, Prefix, RevokedAt (+1 more)

### Community 210 - "RetentionPurgeService"
Cohesion: 0.36
Nodes (3): RetentionOptions, PurgeInterval, RetentionPurgeService

### Community 211 - "ADR-0011: Hand-written UCP wire models, checked against the vendored schemas"
Cohesion: 0.40
Nodes (4): ADR-0011: Hand-written UCP wire models, checked against the vendored schemas, Consequences, Context, Decision

### Community 213 - "RulesRecord"
Cohesion: 0.50
Nodes (4): RulesRecord, Currency, Rates, Revision

### Community 214 - "CanonicalProduct"
Cohesion: 0.28
Nodes (4): CanonicalProduct, CanonicalVariant, SearchFilter, PushedDownCategory

### Community 215 - "Operate mode depth (and Read notes)"
Cohesion: 0.22
Nodes (9): Color, Components, Layout, Motion, Operate mode depth (and Read notes), Product constraints, Product permissions, The product slop test (+1 more)

### Community 220 - ".Resolve"
Cohesion: 0.33
Nodes (3): LookupResolver, InputCorrelation, LookupResolverTests

### Community 221 - "KeyRecord"
Cohesion: 0.22
Nodes (9): KeyRecord, CreatedAt, Id, PublishedUntil, RetiredAt, RevokedAt, Status, X (+1 more)

### Community 222 - "UcpIntegrator.Api.Endpoints.Agents.Contracts"
Cohesion: 0.29
Nodes (4): IssueApiKeyRequest, RegisterAgentRequest, UpdateAgentRequest, UcpIntegrator.Api.Endpoints.Agents.Contracts

### Community 223 - "typeset.md"
Cohesion: 0.22
Nodes (8): Apply, Line breaks, Live-mode signature params, Optical alignment, Set the system, Two isolated assessments, Verify, Visitor mode

### Community 224 - "ConnectorRecord"
Cohesion: 0.29
Nodes (7): ConnectorRecord, ActiveDefinition, ActiveVersionNumber, CreatedAt, Id, Name, Revision

### Community 228 - "RedisAgentRateLimiter"
Cohesion: 0.38
Nodes (3): RateLimitDecision, Admit, RedisAgentRateLimiter

### Community 229 - "main.tsx"
Cohesion: 0.29
Nodes (5): root, @fontsource-variable/noto-sans, @fontsource-variable/noto-sans-georgian, @fontsource-variable/noto-sans-mono, react-dom

### Community 230 - "ConnectorManifest"
Cohesion: 0.11
Nodes (12): PaymentPath, CashOnDelivery, HostedPage, SavedToken, WalletToken, ConnectorManifest, IsComplete, PortSupport (+4 more)

### Community 231 - "AccessRecord"
Cohesion: 0.40
Nodes (5): AccessRecord, Id, ProfileUrl, RateLimitPerMinute, Status

### Community 232 - "UcpContext"
Cohesion: 0.40
Nodes (4): UcpContext, AddressCountry, Currency, Language

## Ambiguous Edges - Review These
- `Admin Roles (Admin, Integrator, Viewer)` → `Frontend Architecture Constitution`  [AMBIGUOUS]
  frontend/ucp-integrator-ui/PRODUCT.md · relation: references

## Knowledge Gaps
- **722 isolated node(s):** `PermitLimit`, `Window`, `Microsoft.AspNetCore.OpenApi`, `Microsoft.EntityFrameworkCore.Design`, `OpenTelemetry.Exporter.OpenTelemetryProtocol` (+717 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 1749 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **31 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `init()` connect `setLiveState` to `typeset.md`, `SKILL.md`, `live-browser.js`, `captureElementToBlob`, `Init flow`, `el`, `resumeSession`, `initPageChat`, `actOnAgentTarget`, `live.md`?**
  _High betweenness centrality (0.044) - this node is a cross-community bridge._
- **What connects `PermitLimit`, `Window`, `Microsoft.AspNetCore.OpenApi` to the rest of the system?**
  _722 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `Result` be split into smaller, more focused modules?**
  _Cohesion score 0.050505050505050504 - nodes in this community are weakly interconnected._
- **Why does `url()` connect `live.md` to `authQueries.ts`?**
  _High betweenness centrality (0.035) - this node is a cross-community bridge._
- **Should `CI and Telemetry Pipeline` be split into smaller, more focused modules?**
  _Cohesion score 0.06747638326585695 - nodes in this community are weakly interconnected._
- **Why does `UcpIntegrator.BuildingBlocks.Results` connect `UcpIntegrator.BuildingBlocks.Results` to `UcpIntegrator.Api.Ucp`, `SecretErrors.cs`, `microsoft_entityframeworkcore`, `UcpIntegrator.Application.Abstractions.Commerce.Models`, `Error`, `UcpIntegrator.Application.Ucp.Negotiation`, `UcpIntegrator.Application.Abstractions.Security`, `.VerifyAsync`, `UcpIntegrator.Application.Abstractions.Identity`, `SettingsEndpoints.cs`, `AggregateRootTests`, `UcpIntegrator.Domain.Connectors.Definitions`, `UcpIntegrator.Domain.Agents`?**
  _High betweenness centrality (0.029) - this node is a cross-community bridge._

### Low-confidence Hints
_AMBIGUOUS edges — the extractor was unsure. Verify before acting on these._

- **What is the exact relationship between `Admin Roles (Admin, Integrator, Viewer)` and `Frontend Architecture Constitution`?**
  _Edge tagged AMBIGUOUS (relation: references) - confidence is low._