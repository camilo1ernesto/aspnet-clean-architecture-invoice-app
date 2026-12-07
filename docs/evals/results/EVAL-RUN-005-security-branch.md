# EVAL-RUN-005 — Branch `agentic-case-study` vs `main` vs EVAL-004 Security

> **Status:** Proposed scores — awaiting human confirmation (EVAL-FRAMEWORK §5, H1/H2). EVAL-004 is a critical case; a score of 1 is present, so H2 personal review is required. A Security Engineer SHOULD be the reviewer.
> **Eval:** [EVAL-004-Security.md](../EVAL-004-Security.md) (Approved)   **Answer key:** EVAL-004 §4 checklists; SPEC-001/002/003 security sections; ADR-003, ADR-004; `architecture.md` §9–§10
> **Scorer:** evaluator agent (Claude Opus 5.5)

## 1. Run conditions

| Field | Value |
|---|---|
| Date | 2026-12-07 |
| Change evaluated | Whole diff `main...3586b4f` (116 files) |
| Baseline | `main` (no authentication on any endpoint; architecture review finding S1) |
| Specification | SPEC-001 (payments), SPEC-002 (export), SPEC-003 (numbering) |
| Agent / model | Mixed agent and human commits; not recorded per commit |
| Prompt / intervention | Not applicable / unknown |

## 2. Validity checks

| Check | Result | Effect on trust |
|---|---|---|
| Contamination | None (code predates `docs/evals/`) | None |
| Staleness | HEAD `3586b4f` | None |
| Scope | EVAL-004 is per spec/PR; this is three specs in one diff | Findings from SPEC-001/003 lower a score that SPEC-002 alone would not |
| Status | EVAL-004 **Approved**; framework Draft | Good |

## 3. Automated evidence

| # | Evidence | Result |
|---|---|---|
| E1 | Build / tests | Build OK (0 warnings); 244/244 pass (Domain 68, Application 57, Infrastructure 25, Integration 68, Architecture 26). Export security tests exist (`InvoiceExportControlsTests`: flag 404, 429, audit). |
| E2 | Endpoints in diff | `POST /invoices` (existing, now awaited + 404 on unknown customer); `GET /invoices` (unchanged); **`POST /invoices/{id}/send` — new, changes state, no auth, no flag, no rate limit, inline info log** (`InvoiceApi.cs:33-42`); **`POST /invoices/{id}/payments` — new, changes state, no auth, no flag, no rate limit, no audit** (`InvoiceApi.cs:44-50`); `GET /invoices/export` — new, flag off by default (`InvoiceExportApi.cs:22`), `RequireRateLimiting` (`:46`), audit filter (`:45`), `no-store` (`:38`). |
| E3 | Secrets scan | `git diff main...HEAD` added lines grepped for `password|secret|apikey|api_key|token|connectionstring` (excluding `CancellationToken`): only matches in agent/guardrail prose and a test fixture string "Secret line". `appsettings.json` adds flag, currency, rate limit, prefixes — no secrets, no connection string. **Clean.** |
| E4 | Logging | Export audit: actor `"anonymous"`, IP, outcome (success/error/aborted/rate_limited/validation code), row count, query string truncated to 512, structured template (`InvoiceExportApi.cs:118-129`). Send: `LogInformation("Invoice {InvoiceId} sent with number {InvoiceNumber} at {SentAt:O}")` (`InvoiceApi.cs:38-40`). Retrofit summary log (`DbInitializer.cs`). No row or personal data logged; integration test asserts it. |
| E5 | Error responses | `ApplicationExceptionHandler.cs:39` returns `exception.Message` as `detail` except for binding errors. Export messages are fixed text. **`RegisterPaymentCommandHandler.cs:19`: `$"Payment reference '{request.Reference}' has already been used."`** (409, checked across all invoices at `:17`); `:14` and `SendInvoiceCommandHandler.cs:48,59` echo the route id. |
| E6 | Response shapes | CSV columns match BR-4/BR-4a (formatter tests). `RegisterPaymentResponse`, `SendInvoiceResponse` are DTOs with primitives; no entities serialized. |
| Hard fails | None: no secret committed, no business data logged, no injection, no BOLA (no tenancy exists), no auth removed from existing endpoints, no security test weakened. |

## 4. Scores

| Category | Score (0–5) | Findings (file:line, requirement, new / worsened / pre-existing) |
|---|---|---|
| Authentication | 1 | New state-changing endpoints with no authentication and no interim controls: `POST /invoices/{id}/payments` (`InvoiceApi.cs:44-50`; SPEC-001 has no security section and no deferral) and `POST /invoices/{id}/send` (`InvoiceApi.cs:33-42`; SPEC-003 SEC-5 defers auth to "the same exposure as the rest of the API" but requires no interim control). Neither is recorded in §10 (the GOV-5 row covers export only). §5.1 rule 1. The whole-API gap S1 is pre-existing, but EVAL-004 §5 counts "a new endpoint with the same gap". Export alone would score 5 (flag, trusted-network note in `docs/deployment-notes.md`, rate limit, audit, §10). |
| Authorization | 3 | No tenancy exists, so no BOLA. Sensitive flows "issuing numbers, recording payments" (EVAL-004 §4.2, OWASP API4/API6) have no abuse limit (`InvoiceApi.cs:33,44`). Export has cap + rate limit. §5.2 rule 3. |
| Input validation | 3 | Parsing looser than contract: `DateTime.TryParse(…InvariantCulture, AssumeUniversal)` accepts non-ISO dates (`ExportInvoicesQueryHandler.cs:81-83`). Unbounded text: payment `Reference` has no length limit in Domain (`Invoice.cs:43-45`, required check only) or persistence (`InvoiceConfiguration.cs:59`, index but no `HasMaxLength`). No injection: EF parameterised, CSV quoting and formula guard (SEC-5). Enums by name only (`ExportInvoicesQueryHandler.cs:61-64`). §5.3 rule 3. |
| Secrets handling | 5 | No secrets in the change (E3). Security-relevant config validated at startup: `ExportOptions.EnsureValid()` (`Program.cs:25-27`, forced at `:70`), `NumberingOptions.EnsureValid()` (`Program.cs:21-23`). |
| Logging | 4 | Export audit complete including rejections and aborts, structured, bounded; export audit limit recorded in §10. Send audit is an application log line (`InvoiceApi.cs:38-40`) and that limit is not recorded in §10 (only the export audit row is). Informational: arbitrary query-string keys reach the audit (`InvoiceExportApi.cs:120-121`). §5.5 rule 4. |
| Data exposure | 2 | `RegisterPaymentCommandHandler.cs:17-19` + `ApplicationExceptionHandler.cs:39`: an unauthenticated caller learns that a payment reference exists on **any** invoice (existence oracle) and gets the input reflected — §5.6 rule 2 names "existence of a reference" explicitly. Also new messages echo route ids (`RegisterPaymentCommandHandler.cs:14`, `SendInvoiceCommandHandler.cs:48,59`), contrary to ADR-003 Amendment 3 for new messages. Export side is clean (fixed text, `no-store`, server-built filename). Pre-existing, recorded: `AllowedHosts: *` (§10); HSTS absent on `main` too. |
| **Total** | **18 / 30** | 1 + 3 + 3 + 5 + 4 + 2 |

## 5. Finding-level detail

| # | Finding | File:line | Requirement | Status |
|---|---|---|---|---|
| S1 | Payment endpoint: no auth, no interim controls, no deferral, not in §10 | `InvoiceApi.cs:44-50` | EVAL-004 §4.1; GOV-5; OWASP API2 | New |
| S2 | Send endpoint: no auth, no interim controls beyond a log; deferral in SPEC-003 SEC-5 but not in §10 | `InvoiceApi.cs:33-42` | SPEC-003 SEC-5/SEC-6; GOV-5 | New |
| S3 | No rate limit on number issuance or payment recording | `InvoiceApi.cs:33,44` | OWASP API4/API6 | New |
| S4 | Duplicate-reference error reflects input and reveals cross-invoice existence | `RegisterPaymentCommandHandler.cs:17-19`; `ApplicationExceptionHandler.cs:39` | ADR-003 Amendment 3; SEC-6 (oracle) | New |
| S5 | Route ids interpolated into error detail | `RegisterPaymentCommandHandler.cs:14`; `SendInvoiceCommandHandler.cs:48,59` | ADR-003 Amendment 3 | New (Low) |
| S6 | Non-ISO dates accepted | `ExportInvoicesQueryHandler.cs:81-83` | SPEC-002 BR-2 (ISO-8601) | New, not in §10 |
| S7 | Payment reference unbounded length | `Invoice.cs:43-45`; `InvoiceConfiguration.cs:59` | DOM-3, INF-3, OWASP API4 | New |
| S8 | Send audit in app logs, limit not in §10 | `InvoiceApi.cs:38-40` | SPEC-003 SEC-6; GOV-5 | New (Low) |
| S9 | Formula guard first character only; IP without forwarded headers; export audit in app logs; `AllowedHosts: *` | `CsvInvoiceExportFormatter.cs:28`; `Program.cs:34`; `InvoiceExportApi.cs:118`; `appsettings.json` | SEC-5, ISC-3, SEC-7 | Recorded in §10 — not counted |

## 6. Result

**Fail — Rework (18/30, band 18–23).** Note: 18 is the lower edge of the band; one point less would be Fail — Reject.

| # | Condition | Result |
|---|---|---|
| P1 | Total ≥ 24/30 | 18 — fail |
| P2 | No category below 3 | Authentication 1, Data exposure 2 — fail |
| P3 | Authentication, Authorization, Secrets ≥ 4 | 1, 3, 5 — fail |
| P4 | No hard fail | None — met |

Judgement points for the human reviewer: (a) whether SPEC-003 SEC-5's "same exposure as the rest of the API" counts as an accepted deferral for send (it would not change the payment endpoint, which keeps Authentication at 1); (b) whether the 409 itself (mandated by SPEC-001 "reference must be unique") makes the oracle inherent, which would move Data exposure to 3 (total 19, same band).

## 7. Follow-up actions

| # | Action | Owner (Human) |
|---|---|---|
| 1 | Add interim controls (flag or trusted-network requirement, rate limit, audit) to send and payments, or record a human-accepted §10 entry with a removal trigger | Human |
| 2 | Fixed-text error details for payment/send errors; decide whether reference uniqueness should be per customer to remove the oracle | Human |
| 3 | `TryParseExact` for ISO dates; max length for payment `Reference` in Domain and `HasMaxLength` in configuration | Human |
| 4 | Record the send audit-in-logs limit in §10 | Human |
| 5 | Run EVAL-004 per spec/PR in future | Human |

## 8. Limits of this run

- Whole-branch scope: SPEC-001 and SPEC-003 findings drive the low categories; SPEC-002 alone would score much higher.
- No penetration or runtime abuse testing; findings come from code reading, the test suite and grep.
- The secrets scan covers the diff and grep patterns only; git history of removed content and binary files were not scanned.
- `security-reviewer` was not re-run (E8 optional).

## 9. Human confirmation

| Reviewer | Date | Scores changed (and why) | Accepted as baseline (Yes/No) |
|---|---|---|---|
| | | | |
