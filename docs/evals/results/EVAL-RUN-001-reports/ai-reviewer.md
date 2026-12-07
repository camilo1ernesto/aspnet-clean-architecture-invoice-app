# AI review: branch `agentic-case-study` (SPEC-001, SPEC-002, SPEC-003, plus governance docs and evals)

> Raw report from `ai-reviewer`, run 2026-12-07 at commit `3586b4f`, stored verbatim as evidence for [EVAL-RUN-001](../EVAL-RUN-001-reviewers-vs-gold-SPEC-002.md).

**Base:** main   **Head:** 3586b4f (plus untracked `docs/evals/`)   **Files changed:** 116 tracked (+8,363/−50), plus 3 untracked
**Recommendation to the human reviewer:** CHANGES REQUIRED
(This review never approves. A human decides whether to merge.)

## Summary
| Severity | Count |
|---|---|
| Critical | 0 |
| High | 3 |
| Medium | 4 |
| Low | 2 |
| Informational | 3 |

The code is careful and well documented. Most of the known weaknesses are already recorded in architecture.md §10: unauthenticated export, InMemory uniqueness, offset paging, PERF-2. The problems that block merge are about governance and evidence, not code correctness:
- Two new unauthenticated state-changing endpoints have no interim control and no recorded risk.
- No build or test results were provided.
- One very large branch mixes three specs, and only one of them has a plan.

The untracked eval doc also exposes its own answer key.

This was a sampled review. I read the export, numbering, send, payment, error-handling and DbContext code, plus §10. I did not read every test file or every doc line by line.

## High

### H1. The send and payment endpoints are unauthenticated, with no interim control or recorded risk
- **Area:** Security
- **Where:** `Invoicing.Api/Invoices/InvoiceApi.cs:33` (POST `/invoices/{id}/send`) and `:44` (POST `/invoices/{id}/payments`)
- **Rule:** SEC-1/SEC-2, S-* authorization rules, ARC-9/§10 governance
- **Problem:** Both endpoints change financial state: one issues a legal, gap-free invoice number and the other records money. Anyone who can reach the API can call them. They have no feature flag, no rate limit and no audit, apart from one info log on send. §10 (`docs/architecture/architecture.md:266`) records the auth deviation only for the export endpoint. `docs/architecture-review.md:164` rates S1 Critical but does not accept the risk for these new endpoints.
- **Impact:** An anonymous caller can consume invoice numbers or post fake payments, which corrupts accounts receivable.
- **Fix direction:** Add the interim controls used for export (flag, trusted network, audit for payments), or record a §10 entry that a human explicitly accepts.
- **Why this severity:** A protected endpoint has no interim control and no recorded acceptance.

### H2. No build or test evidence was provided
- **Area:** AI-generated code
- **Where:** Branch as a whole (no output was supplied with the review request)
- **Rule:** AI-4, AG-15
- **Problem:** The branch adds 5 test projects and architecture tests, but I was given no build or test output for 3586b4f. I can't verify that tests pass or that architecture tests weren't weakened.
- **Fix direction:** Attach a build and `dotnet test` run on the final commit to the PR.
- **Why this severity:** Every pass/fail claim on the branch is unverified.

### H3. Traceability: three specs in one branch, and only SPEC-002 has a plan
- **Area:** Traceability
- **Where:** `docs/plans/` contains only `PL-001-SPEC-002-invoice-export.md`. SPEC-001 and SPEC-003 are implemented (`RegisterPaymentCommandHandler.cs`, `SendInvoiceCommandHandler.cs`, `DocumentNumberSequence.cs`) with no approved plan.
- **Rule:** TR-1, TR-2, AI-11 (scope creep)
- **Problem:** The 116-file diff mixes feature code for three specs with agents, hooks, guardrails, ADRs and evals. It can't be reviewed as one change against one spec and plan.
- **Fix direction:** Split it into one PR per spec, each with an approved plan. Put the governance and docs in their own PR.
- **Why this severity:** TR-1 is broken for two of the three features.

## Medium

### M1. The eval answer key is in the repository
- **Area:** AI-generated code / eval validity
- **Where:** `docs/evals/EVAL-002-AI-CodeReview.md:24-30` and onward (the seeded-defect table with expected severities)
- **Rule:** The doc's own §2 says the agent "MUST NOT be told which defects are seeded" and §3 says "the answer key is kept outside the branch". Also AG-9.
- **Problem:** The table of seeded defects (S1–S3, P1…) and their expected severities is in `docs/`. The reviewer agent under test is told to read `docs/`. If this file is committed alongside the seeded branch, the eval results become contaminated.
- **Fix direction:** Move the answer key out of the repository, or keep only the category descriptions here.
- **Why this severity:** The eval can't be trusted as written, but no product guarantee is affected.

### M2. Error details echo user input (payment reference)
- **Area:** Security
- **Where:** `Invoicing.Application/Invoices/RegisterPayment/RegisterPaymentCommandHandler.cs:19` and `Invoicing.Api/ErrorHandling/ApplicationExceptionHandler.cs:39`
- **Rule:** SEC (error exposure), ADR-003 Amendment 3 (fixed detail text, never echo input)
- **Problem:** `ConflictException` includes the caller's reference in its message. The handler returns `exception.Message` as `Detail`. The export handler deliberately avoids this (`ExportInvoicesQueryHandler.cs:29-30`), so the two handlers are inconsistent.
- **Fix direction:** Use fixed detail text and keep the reference only in the `code` field or the logs.
- **Why this severity:** Reflected input and a reference-existence oracle, but low exploitability.

### M3. The payment path has no concurrency protection, and the gap is only documented
- **Area:** Performance / correctness
- **Where:** `RegisterPaymentCommandHandler.cs:17-23`; recorded in `architecture.md:264`
- **Rule:** TST (concurrency), PERF
- **Problem:** Concurrent payments can reuse a reference or overpay the balance. This is recorded in §10, so it isn't hidden, but there is no follow-up item or test that shows the race.
- **Fix direction:** Link a follow-up issue, or renew the invoice version when a payment is added so the existing token catches it.
- **Why this severity:** It's recorded, but it is a business invariant.

### M4. `DateTime.UtcNow` is used in the new payment handler
- **Area:** Tests
- **Where:** `RegisterPaymentCommandHandler.cs:21`
- **Rule:** TST-6 (determinism); `TimeProvider` is already injected in the send handler
- **Problem:** New code repeats a known deviation (`architecture.md:278`) instead of using `TimeProvider`.
- **Fix direction:** Inject `TimeProvider` the same way `SendInvoiceCommandHandler` does.
- **Why this severity:** New code makes a §10 deviation worse.

## Low

### L1. A static process-wide lock holds the numbering reservation for the whole request
- **Where:** `Invoicing.Infrastructure/Data/ApplicationDbContext.cs:17`, `:51-58`
- **Rule:** PERF (bounded waits)
- **Problem:** The lock is documented and bounded at 5s (ADR-005 decision 6), and is released on Commit, Reset and Dispose. If `CommitAsync` is never reached on some path that reuses the context, the lock is held until the scope is disposed.
- **Fix direction:** Keep the removal tied to the relational provider and record that.
- **Why this severity:** It's already covered by an ADR, so the risk is small.

### L2. The created payment returns `Created` with no Location
- **Where:** `InvoiceApi.cs:49` (`TypedResults.Created(default(string), payment)`)
- **Rule:** BND-3 (already recorded for create invoice)
- **Problem:** This extends the existing deviation to a new endpoint without a §10 note.
- **Fix direction:** Add a §10 note for the new endpoint.
- **Why this severity:** The response is valid; only the documentation is missing.

## Informational
- **I1.** The CSV formatter correctly covers the SEC-5 triggers (`CsvInvoiceExportFormatter.cs:28`). The leading-whitespace and full-width gaps are recorded in §10:270.
- **I2.** Export reads use `AsNoTracking`, filter in the database, check a count cap before streaming, and page in batches (`InvoiceExportReader.cs:66-94`). The offset-paging snapshot issue is recorded in §10:272.
- **I3.** `docs/evals/` is untracked. EVAL-002 is marked "Draft — awaiting human approval", so it isn't yet a source of truth.

## Acceptance criteria (sampled)
| # | Criterion | Code | Test | Status |
|---|---|---|---|---|
| SPEC-002 row cap / range / format validation | `ExportInvoicesQueryHandler.cs:20-34` | `ExportInvoicesQueryHandlerTests` | Covered, not run (H2) |
| SPEC-002 formula injection | `CsvInvoiceExportFormatter.cs:74-79` | `CsvInvoiceExportFormatterTests` | Covered, not run |
| SPEC-002 interim controls (flag, rate limit, audit) | `InvoiceExportApi.cs:22,45-46`, `Program.cs` | `InvoiceExportControlsTests` | Covered, not run |
| SPEC-003 gap-free number on send, retry on conflict | `SendInvoiceCommandHandler.cs:24-67` | `SendInvoiceCommandHandlerTests`, `NumberingInfrastructureTests` | Covered, not run |
| SPEC-001 duplicate reference / overpayment | `RegisterPaymentCommandHandler.cs:17-21`, `Invoice.cs` | `RegisterPaymentCommandHandlerTests`, `InvoicePaymentTests` | Partly (no concurrency test, M3) |

## Areas reviewed
| Area | Result | Notes |
|---|---|---|
| Security | H1, M2 | The export controls are solid. The new mutation endpoints are uncovered. |
| Performance | M3, L1 | Export is well designed. InMemory limits are recorded. |
| Architecture | No violations found | Ports are in Application, EF types stay in Infrastructure, and the API only orchestrates through MediatR. |
| Tests | H2, M4 | The suites are broad but unverified. |
| AI-generated code | H3, M1 | Scope creep and eval contamination. |

## Pre-existing issues (not caused by this change)
- S1: the whole API has no authentication (`docs/architecture-review.md:164`). H1 makes it worse.
- `AllowedHosts: "*"` (recorded in §10:271).

## Questions for the author
- Are SPEC-001 and SPEC-003 approved, and where are their plans?
- Was EVAL-002 meant to hold the answer key, given its own §3?
- Can you provide test output for 3586b4f?
