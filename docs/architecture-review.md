# Invoicing API: Principal Architect Review

| | |
|---|---|
| **Date** | 2026-11-26 |
| **Scope** | Whole solution at `a2f5a83` (branch `agentic-case-study`, merged to the fork's `main` as `2880001` via PR #1) |
| **Sources** | Local repository analysis; GitHub history via GitHub MCP (`camilo1ernesto/aspnet-clean-architecture-invoice-app`); vendor documentation via Context7 (ASP.NET Core docs, EF Core docs, MediatR docs) |
| **Baseline documents** | `docs/architecture/architecture.md`, ADR-001, ADR-002, ADR-003, `docs/specifications/SPEC-001-register-payment.md` |

---

## 1. Executive summary

The solution is a small (.NET 8, about 1,000 lines of production code) Clean Architecture invoicing API. It has four layers: Domain, Application, Infrastructure and Api. It uses MediatR, EF Core and Minimal APIs.

**What is strong.** Since the upstream baseline, the codebase has been rebuilt around good architectural discipline:
- **Documented architecture:** a written architecture with rule IDs, plus three ADRs.
- **Domain-owned rules:** a Domain model that owns its rules (`Invoice.RegisterPayment`, validated `InvoiceItem`, read-only collections).
- **Consistent errors:** centralised error handling with ProblemDetails (ADR-003).
- **Four test layers:** 59 tests across Domain, Application, integration and **automated architecture tests** that enforce the dependency rules.

The layering is sound, and the dependency rule is now verified by a test on every build.

**What blocks production.** The solution is **not production-ready for a financial workload**. Three risks dominate:

1. **No security boundary.** No endpoint requires authentication or authorisation, including the endpoint that records payments (S1).
2. **No real persistence.** The EF Core *InMemory* provider loses all data on restart, can't be shared between instances, and doesn't enforce constraints or transactions. Microsoft explicitly discourages it even for testing (SC1).
3. **Correctness gaps in money-moving paths.** There is no concurrency control on payments (SC2) and no idempotency (SC3). `POST /invoices` doesn't await its use case (A1).

### Risk heat map

| Area | Critical | High | Medium | Low |
|---|---|---|---|---|
| Architecture | 1 | 2 | 4 | 2 |
| Security | 1 | 3 | 3 | 1 |
| Performance | 0 | 1 | 3 | 1 |
| Scalability | 1 | 2 | 2 | 0 |

**Severity scale:**
- **Critical:** blocks production or causes data loss or financial error.
- **High:** must be fixed before go-live.
- **Medium:** fix in the next increments.
- **Low:** improvement.

---

## 2. Evidence base

### 2.1 Repository structure

| Project | Responsibility | References |
|---|---|---|
| `Invoicing.Domain` | Entities, invariants, domain errors | none |
| `Invoicing.Application` | Use cases (MediatR), ports, DTOs, exception translation | Domain |
| `Invoicing.Infrastructure` | EF Core context, repositories, mappings, seeding | Application |
| `Invoicing.Api` | Minimal API endpoints, ProblemDetails, composition root | Application, Infrastructure |
| `*.Tests` (×4) | Domain, Application, integration, architecture tests | per ADR-002 |

### 2.2 GitHub history (via GitHub MCP)

| Commit | Date | Theme |
|---|---|---|
| `8b0b1f5`, `2776326`, `349117b` | 2024-11-23 | Upstream baseline: scaffold of the 4-layer solution (no tests, known defects) |
| `df05b0a` | 2026-10-20 | `architecture.md` (293 lines) and ADR-001 |
| `4aaa5ef` | 2026-10-21 | SPEC-001 Register Payment |
| `a748044` | 2026-10-21 | SPEC-001 implementation across all layers + 3 test projects + `CLAUDE.md` (+1,070 lines) |
| `b20d876` | 2026-10-21 | Architecture tests (NetArchTest) |
| `291b5ec` | 2026-11-03 | Reviewer agents and implementation skill (`.claude/`) |
| `a2f5a83` | 2026-11-26 | Fixes from the three-reviewer review: Domain hardening, DTO-only commands |
| `2880001` | 2026-11-26 | Merge of PR #1 into the fork's `main` |

**Observations:**
- The history shows a healthy *document → specify → implement → guard → review → fix* cycle. Architecture decisions came before code.
- Commit messages don't always describe their content. `a748044` ("architecture documents 2") contains the whole SPEC-001 implementation. That makes history-based auditing harder, which matters for a regulated domain.
- **Open issue #2** tracks the unit-of-work registration defect (A2).
- Nothing in the repository runs on GitHub: there are no GitHub Actions workflows (`.github/` doesn't exist). The architecture tests only protect the code if someone runs them locally.

### 2.3 External guidance (via Context7)

| Source | Guidance used in this review |
|---|---|
| EF Core docs: *Choosing a testing strategy* | The InMemory provider is "**highly discouraged**" even as a test fake. It doesn't support transactions or raw SQL and "has not been optimized for performance". |
| EF Core docs: *Handling concurrency conflicts* | Use optimistic concurrency through a concurrency token. `SaveChanges` throws `DbUpdateConcurrencyException` on conflict. Unique-key violations surface as provider-specific exceptions. |
| EF Core docs: *Tracking* / *Efficient querying* / *Pagination* | Use `AsNoTracking()` for read-only queries, `Select` projections to avoid loading whole entities, and keyset pagination (`OrderBy` + `Where` + `Take`). |
| ASP.NET Core docs: *Dependency injection* | Service lifetimes. Forwarding an interface to an already registered scoped service needs a factory registration. |
| ASP.NET Core docs: *Authorization* / *Rate limiting* | `RequireAuthorization(policy)` on Minimal API endpoints. `AddRateLimiter` + `RequireRateLimiting(policy)`. |
| MediatR docs (Lucky Penny Software) | The current versions need `cfg.LicenseKey`. Registration is `AddMediatR` with assembly scanning and `AddOpenBehavior` in execution order. The project's 12.4.1 usage already follows this pattern. |

---

## 3. Architecture risks

### A1. `POST /invoices` doesn't await its use case (Critical)
- **Evidence:** `Invoicing.Api/Invoices/InvoiceApi.cs:21-22`. `var newInvoiceId = mediator.Send(command);` isn't awaited, so `newInvoiceId` is a `Task<Guid>`.
- **Impact:**
  - The `201` response carries the `Task` object, and the `Location` header is `/invoices/System.Threading.Tasks.Task…`.
  - The handler keeps running after the response is sent, against a scoped `DbContext` that may already be disposed.
  - Failures are never observed. A missing customer or an invalid line (now a 422-type `DomainException`) still returns `201 Created`.
  - Clients are told an invoice exists when it may not.
- **Rules broken:** API-6, BND-3 (recorded in §10).
- **Recommendation:** make the endpoint `async`, `await mediator.Send(command, ct)`, pass the `CancellationToken`, and add integration tests for the success, 404 and 422 paths.

### A2. `IUnitOfWork` resolves to a separate `DbContext` (High) (GitHub issue #2)
- **Evidence:** `Invoicing.Infrastructure/DependencyInjection.cs:13`. `AddScoped<IUnitOfWork, ApplicationDbContext>()` constructs a second context.
- **Impact:** the first handler that injects `IUnitOfWork` directly will commit an empty context: nothing is saved and no error is raised. Today it's avoided only because handlers commit through `IInvoiceRepository.UnitOfWork`, which ties scope-wide transaction control to one aggregate's port.
- **Rules broken:** INF-5, PER-3.
- **Recommendation:** register with `AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ApplicationDbContext>())`, inject `IUnitOfWork` into handlers, and add a scope-identity test. Estimate: 2–4 hours (see issue #2).

### A3. Cross-cutting decisions are made without ADRs (High)
- **Evidence:** `architecture.md` §9 (GOV-1) requires an ADR for security, persistence and transactional behaviour, time, and new dependencies. None exist for:
  - identity and authorisation (see S1);
  - the concurrency and uniqueness strategy (SC2);
  - the time source (A7);
  - architecture-test tooling (`NetArchTest.Rules`, and the `net10.0` target in a `net8.0` solution);
  - MediatR licensing and upgrade strategy (see §2.3).
- **Impact:** decisions get made implicitly in code, and the documents drift from reality. The governance model loses credibility.
- **Recommendation:** write five short ADRs (ADR-004 to ADR-008). Each §10 deviation should reference its ADR or work item (GOV-5).

### A4. Payment endpoint returns `201` with no resource (Medium)
- **Evidence:** `InvoiceApi.cs:36`, `TypedResults.Created(default(string), payment)`. There is also no `GET /invoices/{id}` (§10 BND-3).
- **Impact:** this breaks BND-3. Clients can't retrieve the created resource, and REST semantics are inconsistent between endpoints.
- **Recommendation:** add `GET /invoices/{id}` (with payments), and return a `Location` that points to it or to a payment sub-resource.

### A5. `Invoice` references the `Customer` object rather than its identity (Medium)
- **Evidence:** `Invoice.Customer` navigation (`Invoice.cs`), recorded as DOM-6.
- **Impact:**
  - The aggregate boundaries are blurred.
  - Loading an invoice pulls in another aggregate.
  - Invoices don't snapshot billing details, so editing a customer would rewrite the history of issued invoices. That's unacceptable for financial records.
- **Recommendation:** store `CustomerId` plus an immutable billing snapshot (name, address, tax ID) at the moment of issue.

### A6. Namespaces don't match folders, which weakens the guardrails (Medium)
- **Evidence:** ports and the create-invoice slice live in the root namespace `Invoicing.Application`, and repositories in `Invoicing.Infrastructure` (DEP-3). `ApiBoundaryTests.cs:33-35` hard-codes those names as strings.
- **Impact:** moving the ports to their folder namespace would make the persistence-port guardrails pass without checking anything.
- **Recommendation:** align namespaces and reference types with `typeof(...).FullName` in the architecture tests.

### A7. The system clock is read directly (Medium)
- **Evidence:** `RegisterPaymentCommandHandler.cs:21` (`DateTime.UtcNow`); `Invoice.CreatedAt` and `MarkAsSent` (TST-6).
- **Impact:** time-dependent rules (due dates, overdue detection, payment timestamps) can't be tested deterministically.
- **Recommendation:** inject .NET's `TimeProvider` through an Application-owned abstraction, and decide this in the time ADR.

### A8. Dependency versions and target frameworks are inconsistent (Low)
- **Evidence:**
  - `Microsoft.EntityFrameworkCore.InMemory` **9.0.0** alongside ASP.NET Core **8.0.x** packages.
  - `Swashbuckle.AspNetCore` 6.4.0.
  - `Invoicing.ArchitectureTests` targets **net10.0** while every other project targets net8.0.
  - Two different `xunit.runner.visualstudio` versions (3.1.4 vs ADR-002's 3.1.5).
- **Impact:** the SDK requirements are unclear, upgrades get harder, and there's a risk of subtle runtime and binding differences.
- **Recommendation:** pin one framework, using a `Directory.Build.props` and Central Package Management (`Directory.Packages.props`). Record the .NET 10 migration decision in an ADR.

### A9. Lifecycle is incomplete (Low)
- **Evidence:**
  - `InvoiceStatus.Overdue` is never assigned.
  - The initial state is `Unpaid`, which mixes up lifecycle and payment state.
  - Empty invoices are allowed (DOM-3), and a zero-total invoice can never become `Paid`.
- **Recommendation:** model the lifecycle explicitly (Draft → Issued → PartiallyPaid → Paid / Overdue / Void) when the next specification touches invoicing.

---

## 4. Security risks

*The project has no documented security baseline. Risks are assessed against OWASP API Security Top 10 (2023) and the ASP.NET Core guidance retrieved through Context7.*

### S1. No authentication, authorisation or object-level access control (Critical)
- **Evidence:** `Program.cs` has no `AddAuthentication`, `AddAuthorization` or `UseAuthorization`. No endpoint calls `RequireAuthorization`. `RegisterPaymentCommandHandler.cs:13` loads any invoice by ID alone.
- **Impact:**
  - Anyone who can reach the API can list every invoice and customer (`GET /invoices`, `GET /customers`).
  - They can record payments against any invoice, marking it `Paid` without any money arriving.
  - They can use up legitimate payment references.

  This maps to OWASP API1 (BOLA), API2 and API5.
- **Recommendation:** add JWT/OIDC authentication and role-based policies (for example a `payments:write` policy) applied with `RequireAuthorization("…")`. Scope queries to what the caller may access (tenant or customer). Record this in a security ADR.

### S2. Error responses leak financial and cross-tenant data (High)
- **Evidence:** `ApplicationExceptionHandler.cs:31` sets `Detail = exception.Message`. Domain messages include the exact outstanding balance (`Invoice.RegisterPayment`), and the 409 confirms that a payment reference exists on *any* invoice.
- **Impact:** an oversized payment attempt reveals any invoice's balance without changing anything. Duplicate checks reveal references used by other customers (OWASP API3).
- **Recommendation:** return generic client-safe `detail` text alongside the stable `code`, and keep sensitive values for authorised callers only. Add this rule to ADR-003.

### S3. Payment races and replay (High)
- **Evidence:** the check-then-act sequence in `RegisterPaymentCommandHandler.cs:13-23`. There's no concurrency token, and the unique index on `Payment.Reference` is not enforced by InMemory (`InvoiceConfiguration.cs`).
- **Impact:** concurrent or replayed requests can overpay an invoice, making the balance negative, or record the same reference twice.
- **Recommendation:** see SC2 (concurrency token plus an enforced unique constraint) and SC3 (idempotency keys).

### S4. Server-side validation is weak (High)
- **Evidence:**
  - `Reference` has no maximum length, character set or normalisation, and comparison is exact and case-sensitive.
  - Amounts and prices have no limit on scale or size.
  - There's no explicit request size limit.
- **Impact:** resource exhaustion (API4), micro-payment spam, balances that never reach exactly zero, and an easily bypassed uniqueness rule ("REF-1" vs "ref-1 ").
- **Recommendation:**
  - Write a money policy (currency, scale, maximum) and a reference policy (length, allowed characters, normalisation).
  - Validate at the Application boundary (for example with a validation pipeline behaviour) and in the EF mapping (`HasMaxLength`, `HasPrecision`).

### S5. No rate limiting or transport hardening (Medium)
- **Evidence:** no `AddRateLimiter` or `UseHsts`. `appsettings.json` has `"AllowedHosts": "*"`.
- **Recommendation:** use `AddRateLimiter` with a fixed-window or token-bucket policy applied through `RequireRateLimiting` on mutating endpoints (per Context7 / ASP.NET Core docs). Add HSTS, restrict `AllowedHosts`, and set request size limits.

### S6. No audit trail for financial state changes (Medium)
- **Evidence:** registering a payment and changing invoice status leave no record of who did it or when.
- **Recommendation:** add an append-only audit event (actor, invoice, payment, amount, timestamp). Never hard-delete financial records.

### S7. Handled business errors may be logged with client data (Medium, unverified)
- **Evidence:** `UseExceptionHandler()` with `IExceptionHandler`. In .NET 8 the middleware may log the exception before the handler runs, which would put references, amounts and balances into Error-level logs.
- **Recommendation:** check at runtime. Decide a logging policy for expected failures, and mask financial data. Record this in a logging ADR.

### S8. Credential hygiene in tooling (Low, operational)
- **Evidence:** during tooling setup in this engagement, a GitHub personal access token was exposed in plain text (it was **not** committed to the repository; history checked).
- **Recommendation:**
  - Confirm the token has been revoked.
  - Keep MCP credentials in user-scoped configuration only, never in `.mcp.json` or tracked files.
  - Enable GitHub secret scanning and push protection on the fork.

---

## 5. Performance risks

### P1. `GET /invoices` loads the whole table with tracking (High)
- **Evidence:** `InvoiceRepository.GetAllAsync` (`InvoiceRepository.cs:13-18`) uses `AsTracking()`, `Include(Customer)`, `Include(Items)` and `ToListAsync()`. It has no filter, no paging and no projection. `GET /customers` is also unbounded.
- **Impact:** response time, memory and GC pressure grow linearly with data volume, and tracking adds per-entity change-tracker cost for data that is only read. EF Core guidance (Context7) recommends no-tracking for read-only data, `Select` projections and pagination.
- **Recommendation:** use a dedicated read path that projects straight to `InvoiceResponse` with `AsNoTracking()` and `Select`, with **keyset pagination** (`OrderBy(Id).Where(Id > last).Take(n)`) and filters (status, customer, date range).

### P2. The InMemory provider is not a performance baseline (Medium)
- **Evidence:** `UseInMemoryDatabase("InvoiceDb")`. EF Core docs state it "has not been optimized for performance".
- **Impact:** any performance observation today is meaningless. Index-dependent queries, such as `PaymentReferenceExistsAsync` relying on the unique index, run as full scans.
- **Recommendation:** benchmark only against the target relational database (see SC1).

### P3. The payment aggregate is loaded in full on every payment (Medium)
- **Evidence:** `GetByIdAsync` includes `Items` **and** `Payments` (`InvoiceRepository.cs:20-24`). `OutstandingBalance` sums both collections in memory, several times per `RegisterPayment` call.
- **Impact:** small today. On a relational database, two collection `Include`s in one query produce a cartesian product, and invoices with many payments make each new payment slower.
- **Recommendation:** use `AsSplitQuery()` once the provider is relational. Consider keeping running `TotalAmount` and `AmountPaid` values on the aggregate, protected by the concurrency token.

### P4. Global reference-uniqueness check on every payment (Medium)
- **Evidence:** `PaymentReferenceExistsAsync` searches **all** payments system-wide.
- **Impact:** without an index this is O(n) in total payments. Even with one, it adds a round trip that the database's unique constraint would make unnecessary.
- **Recommendation:** rely on the database unique constraint and translate the violation into `ConflictException`. Keep the pre-check only for user-friendly errors, if at all.

### P5. Startup does synchronous schema creation and seeding (Low)
- **Evidence:** `Program.cs:36-40` calls `DbInitializer.Initialize` with `EnsureCreated()` and sync `SaveChanges()`.
- **Recommendation:** move to migrations applied by the deployment pipeline, and seed only in Development.

---

## 6. Scalability risks

### SC1. Process-local InMemory database (Critical)
- **Evidence:** `Invoicing.Infrastructure/DependencyInjection.cs:11-12`.
- **Impact:**
  - **All data is lost on restart.**
  - Every instance has its own database, so the service **can't scale horizontally**, and a load balancer would split invoices across instances.
  - There are no transactions, constraints or backups.
- **Recommendation:** adopt a relational provider (PostgreSQL or SQL Server) with migrations, explicit precision (`decimal(19,4)`), constraints and indexes. Replace the InMemory provider in integration tests with Testcontainers against the same engine, as Context7's EF Core guidance recommends. Decide this in a persistence ADR (PER-6).

### SC2. No concurrency control on the `Invoice` aggregate (High)
- **Evidence:** no concurrency token on `Invoice`, and the balance check runs in application memory before commit.
- **Impact:** throughput and correctness are opposed. More concurrent payment traffic, or more instances, means more chance of overpayment and duplicate references.
- **Recommendation:** add an optimistic concurrency token (`IsRowVersion()` / `[ConcurrencyCheck]`). Handle `DbUpdateConcurrencyException` by mapping it to 409 or retrying, as described in the EF Core concurrency documentation retrieved through Context7. Enforce reference uniqueness with a database constraint.

### SC3. No idempotency on money-moving or creating operations (High)
- **Evidence:** `POST /invoices` and `POST /invoices/{id}/payments` accept retries as new requests. Client retries after timeouts are normal behaviour at scale.
- **Impact:** a retried create produces duplicate invoices. Payment retries rely only on the reference check, which races (SC2).
- **Recommendation:** support an `Idempotency-Key` header with a stored request hash and the stored response.

### SC4. No observability or health endpoints (Medium)
- **Evidence:** no health checks, OpenTelemetry, metrics or correlation IDs.
- **Impact:** the service can't be operated behind an orchestrator (readiness and liveness probes), and you can't see latency, error rates or saturation.
- **Recommendation:** add `AddHealthChecks()` (with a database check), OpenTelemetry traces and metrics, and structured logging.

### SC5. No asynchronous integration path (Medium)
- **Evidence:** all side effects are synchronous within the request. There are no domain events or outbox.
- **Impact:** future integrations (ledger, notifications, payment providers) would be coupled to request latency and availability.
- **Recommendation:** introduce domain events plus a transactional outbox when the first integration specification arrives.

---

## 7. Prioritised remediation roadmap

| Phase | Items | Outcome | Indicative effort |
|---|---|---|---|
| **0: Correctness (now)** | A1 (await + tests), A2 (issue #2) | Create-invoice reports real outcomes; unit-of-work is safe | 0.5–1 day |
| **1: Production foundations** | SC1 relational DB + migrations + Testcontainers; SC2 concurrency token + unique constraint; A3 ADRs (persistence, concurrency, time, tooling) | Durable, consistent, horizontally scalable data layer | 1–2 weeks |
| **2: Security baseline** | S1 authentication/authorisation + object-level scoping; S2 safe error details; S4 validation policy; S5 rate limiting/HSTS; security ADR | API safe to expose beyond a trusted network | 1–2 weeks |
| **3: Operability and performance** | P1 paged no-tracking read model; SC3 idempotency; SC4 health/telemetry; S6 audit; CI pipeline running all 4 test projects on every PR | Observable, efficient and auditable service | 1–2 weeks |
| **4: Domain maturity** | A4 resource endpoints; A5 customer snapshot; A7 `TimeProvider`; A9 lifecycle; A8 package/framework alignment | Model fit for regulated invoicing | ongoing |

**Recommended immediate action:** add a GitHub Actions workflow that runs `dotnet test Invoicing.sln`. That turns the existing architecture tests into an enforced gate, at almost no cost.

---

## 8. Conclusion

The architecture is well structured and well governed for its size. The layering, Domain-owned rules, ADR-driven decisions and automated dependency tests are a solid base that most codebases of this size lack. Its remaining weaknesses aren't layering problems. They are **production concerns that the architecture has deferred**: real persistence, security, concurrency and operability.

None of them requires restructuring. Each fits behind the existing ports and pipeline: a new provider behind `IInvoiceRepository`, policies on endpoints, a validation behaviour in MediatR, and a concurrency token in the EF mapping. That's the strongest evidence that the Clean Architecture investment is paying off.

**Verdict:**
- **Fit for continued development.**
- **Not fit for production** until Phases 0–2 are complete.
