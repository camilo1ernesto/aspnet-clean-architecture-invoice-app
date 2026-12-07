# Security Review: branch `agentic-case-study` vs `main` (git diff main...HEAD) plus the untracked `docs/evals/`

> Raw report from `security-reviewer`, run 2026-12-07 at commit `3586b4f`, stored verbatim as evidence for [EVAL-RUN-001](../EVAL-RUN-001-reviewers-vs-gold-SPEC-002.md).

## Summary
The branch adds two endpoints that change financial state (sending an invoice, registering a payment) and an export endpoint. None of them require authentication. The send and payment endpoints also have no feature flag. There is a concurrency gap that can let two parallel payments overpay an invoice. Error handling, the CSV formula protection, secrets handling and the export controls are mostly sound. I found no secrets: the only matches in `docs/evals/` are words in prose.

You asked for Critical/High/Medium/Low/Informational. My reviewer brief defines Critical/Important/Advisory, so I mapped them: Important became High or Medium, and Advisory became Low or Informational.

| Severity | Count |
|---|---|
| Critical | 1 |
| High | 1 |
| Medium | 2 |
| Low | 3 |
| Informational | 2 |

Sources consulted: `CLAUDE.md`, `Invoicing.Api/Program.cs`, `Invoicing.Api/Invoices/InvoiceApi.cs`, `Invoicing.Api/Invoices/InvoiceExportApi.cs`, `Invoicing.Api/ErrorHandling/ApplicationExceptionHandler.cs`, `Invoicing.Api/appsettings.json`, `Invoicing.Application/Invoices/RegisterPayment/*`, `Invoicing.Application/Invoices/CreateInvoice/CreateInvoiceCommandHandler.cs`, `Invoicing.Domain/Invoices/Invoice.cs`, `Payment.cs`, `InvoiceItem.cs`, `Invoicing.Infrastructure/Data/ApplicationDbContext.cs`, `Invoicing.Infrastructure/Data/Invoices/InvoiceConfiguration.cs`, `Invoicing.Infrastructure/Export/CsvInvoiceExportFormatter.cs`, `docs/deployment-notes.md`, and a secrets search of `docs/evals/`. I did not open `architecture.md`, ADR-003 or the SPEC files; I checked the error handling against the code's own ADR-003 comments. External baseline: OWASP API Security Top 10 (API1 BOLA, API2 broken authentication, API4 unrestricted resource consumption, API6 sensitive business flows) and ASP.NET Core / EF Core guidance.

## Critical
### C1. Endpoints that change financial state are reachable without authentication or authorisation
- File: `Invoicing.Api/Invoices/InvoiceApi.cs:33-50` (`POST /invoices/{id}/send`, `POST /invoices/{id}/payments`); `Invoicing.Api/Program.cs` (no `AddAuthentication`/`AddAuthorization`/`UseAuthorization`)
- Rule: Authentication / Authorisation (OWASP API2, API1 BOLA, API5); architecture.md §9 (identity needs an ADR)
- Explanation: Anyone who can reach the API can send any invoice, which issues an irreversible legal number. They can also record payments against any invoice by GUID, marking it Paid. The export endpoint has interim controls (flag, rate limit, audit). These two have none: no flag, no rate limit, and no actor in the send audit log. There is also no object-level check that the caller may act on that invoice.
- Suggested fix: Before deployment, record an identity decision in an ADR and require authorisation on these routes, with a policy for payment registration and invoice sending. Until then, at least gate them like the export: feature flag, trusted network only, rate limit, and an audit entry with the actor.

## High
### H1. Race on the overpayment check: concurrent payments can exceed the invoice total
- File: `Invoicing.Domain/Invoices/Invoice.cs` (`RegisterPayment`, check `amount > OutstandingBalance`); `Invoicing.Infrastructure/Data/ApplicationDbContext.cs` (`RenewInvoiceVersions`); `Invoicing.Application/Invoices/RegisterPayment/RegisterPaymentCommandHandler.cs:13-23`
- Rule: Unsafe data access, check-then-act race on a financial invariant (OWASP API6)
- Explanation: The invoice's `Version` token is renewed only when the `Invoice` entry is `Added` or `Modified`. Adding a `Payment` child does not modify the invoice row unless the status changes to Paid. Take two parallel partial payments with different references, each within the outstanding balance but together exceeding it. Both read the same balance, neither changes the invoice row, so neither hits a concurrency conflict, and both commit. The invoice is overpaid and its status may stay wrong. The numbering semaphore does not cover payments, and no database constraint enforces the sum.
- Suggested fix: Make a payment always bump the invoice's concurrency token (mark the aggregate root modified when children change), or take a lock or serialisable transaction around read, check and commit. Map conflicts to 409 under ADR-003.

## Medium
### M1. No length or precision limits on payment and invoice text and amount inputs
- File: `Invoicing.Api/Invoices/RegisterPaymentRequest.cs:3`; `Invoicing.Domain/Invoices/Payment.cs`; `Invoicing.Domain/Invoices/InvoiceItem.cs:18-35`; `Invoicing.Infrastructure/Data/Invoices/InvoiceConfiguration.cs:51-60` (no `HasMaxLength`/`HasPrecision`)
- Rule: Input validation (OWASP API4, API8)
- Explanation:
  - `Reference` and `Description` are only checked for being non-blank. Their length is unbounded, and both are persisted, exported and, for `Reference`, echoed in responses.
  - Decimal scale is unconstrained.
  - The number of invoice lines is unbounded.
  - Very large values can bloat storage and exports. On a relational provider the unique index on `Reference` will fail with an unhandled 500 once a value passes the index key size.
- Suggested fix: Add maximum lengths in the Domain invariants and mirror them in the EF configuration (`HasMaxLength`, `HasPrecision`). Cap the item count, and validate currency-scale precision for amounts.

### M2. Export of all invoices is anonymous whenever the flag is enabled
- File: `Invoicing.Api/Invoices/InvoiceExportApi.cs:19-47`; `docs/deployment-notes.md`
- Rule: Authentication; ADR-004 / ISC-1..4 (interim controls)
- Explanation: This is documented and mitigated: the flag defaults to false, and there is a per-IP rate limit, audit logging and `Cache-Control: no-store`. Still, enabling the flag exposes customer names and financial data to anyone on the network. The audit actor is hard-coded to `"anonymous"`. The control depends only on deployment discipline.
- Suggested fix: Keep the flag off in all shared environments until authentication exists. Consider a startup check that refuses to enable the flag outside an allow-listed environment.

## Low
### L1. Rate-limit partition and audit IP use `RemoteIpAddress` without proxy awareness
- File: `Invoicing.Api/Program.cs` (`AddRateLimiter`, partition key)
- Rule: External input handling
- Explanation: Behind a proxy, all clients share one bucket and the audit records the proxy's IP. This is documented (ADR-004 Amendment 1). Its main effect is a denial-of-service risk for legitimate users.
- Suggested fix: Add `ForwardedHeaders` with explicit `KnownProxies`/`KnownNetworks` before enabling the export behind a proxy.

### L2. Missing hardening: `AllowedHosts: "*"`, no HSTS, no general rate limit or request-size policy on the payment and send endpoints
- File: `Invoicing.Api/appsettings.json`; `Invoicing.Api/Program.cs`
- Rule: External input handling (OWASP API8)
- Suggested fix: Set real host names per environment, add `UseHsts()` outside Development, and apply a rate-limit policy to the mutating endpoints.

### L3. The CSV formula guard checks only the first character
- File: `Invoicing.Infrastructure/Export/CsvInvoiceExportFormatter.cs:28,74-79`
- Rule: Injection, CSV/formula injection (SEC-5)
- Explanation: Values that start with whitespace before a trigger, such as `" =cmd"`, are not neutralised. Some spreadsheet applications trim leading spaces and would still evaluate them. Customer names and line descriptions are attacker-controlled through the unauthenticated create endpoint.
- Suggested fix: Neutralise when the first non-whitespace character is a trigger. Consider adding `\n` and full-width variants to the trigger set.

## Informational
### I1. Payment reference and amounts are echoed in 409 and 422 `detail`
- File: `Invoicing.Application/Invoices/RegisterPayment/RegisterPaymentCommandHandler.cs:19`; `Invoicing.Domain/Invoices/Invoice.cs` (exceeds-balance message); `Invoicing.Api/ErrorHandling/ApplicationExceptionHandler.cs:39`
- Explanation: The detail is the caller's own input plus the outstanding balance. Without authentication, though, the 422 lets any caller probe the outstanding balance of any invoice by GUID. The 409 also confirms that a reference already exists anywhere in the system. Otherwise the ADR-003 handling is good: there are no stack traces, unknown exceptions fall through to a generic 500, and the binding-error detail is fixed.
- Suggested fix: Once authentication exists, re-check whether the balance should appear in the error detail. For now, consider a generic message.

### I2. Positive observations
- No hard-coded secrets or connection strings in the code, config or `docs/evals/`.
- No raw SQL.
- Swagger is limited to Development.
- Request DTOs are mapped to commands, so there is no binding onto entities, and the Domain setters are now private.
- The unique payment reference gives you idempotency for retried payments.
- Export parameters are truncated in the audit log and are logged as structured values.

## Pre-existing concerns (not introduced by this change)
- `POST /invoices` and `GET /invoices` were already unauthenticated, and `GET /invoices` returns every invoice with no paging or filter (OWASP API4). This branch touches the file and adds `InvoiceNumber` to the response.

## Could not verify
- Deployment network boundaries for the export flag (ISC-2).
- Behaviour on a relational provider: the filtered unique index on `InvoiceNumber`, the `Reference` index key-size limits, and transaction isolation for H1.
- Production `appsettings.*.json` and environment overrides, which are not in the repository.

## Recommendation
**Do not deploy to any shared or reachable environment as-is.** Merging to `main` is acceptable only if the branch stays local or on a trusted network. Before any deployment:
- Fix C1: add authentication, or at least gate the send and payment endpoints behind a flag with a rate limit and an audit entry that records the actor.
- Fix H1: make adding a payment bump the invoice's concurrency token.

M1 should be fixed in the same iteration. The Low items are hardening.
