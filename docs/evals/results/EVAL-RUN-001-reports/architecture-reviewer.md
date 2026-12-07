# Architecture Review: branch `agentic-case-study` vs `main` (git diff main...HEAD, 116 files), plus untracked `docs/evals/`

> Raw report from `architecture-reviewer`, run 2026-12-07 at commit `3586b4f`, stored verbatim as evidence for [EVAL-RUN-001](../EVAL-RUN-001-reviewers-vs-gold-SPEC-002.md).

Note on severity scale: you asked for Critical/High/Medium/Low/Informational. My role requires the Critical/Important/Advisory scale. It maps as Critical = Critical, Important = High/Medium, and Advisory = Low/Informational.

## Summary
I found no Critical violations. Dependency boundaries hold: the architecture tests pass, and Domain owns the invoice, payment and numbering invariants. There is one Important finding (a BND-3 gap on the new payment endpoint, not recorded in §10) and a few Advisory items. Counts: Critical 0, Important 1, Advisory 4.
Sources consulted: architecture.md, ADR-001, ADR-003, ADR-004, ADR-005 (ADR-002 by reference), SPEC-001, SPEC-002, SPEC-003, CLAUDE.md.
Architecture tests: `dotnet test Invoicing.ArchitectureTests` passed 26 of 26 with 0 failures, so the change introduced no failures and none were already there.

## Important
### I1. `RegisterPayment` returns 201 Created with no Location
- File: Invoicing.Api/Invoices/InvoiceApi.cs:49 (`TypedResults.Created(default(string), payment)`)
- Rule: BND-3, GOV-5
- Explanation: BND-3 says a 201 must have a location that points to a resource the API can serve. This one has no location at all. §10 records the BND-3 deviation only for create-invoice, so this new instance is undocumented. That copies a known deviation as a pattern.
- Recommended action: either return a status that doesn't promise a resource (for example 200), or add a payment resource and set its location. Otherwise, add this instance to §10 with a reference to a work item.

## Advisory
### A1. Send audit logging lives in the endpoint
- File: Invoicing.Api/Invoices/InvoiceApi.cs:37-40
- Rule: none directly. API-2 isn't broken because this is logging, not a business rule. GOV-1 lists logging as cross-cutting.
- Explanation: SPEC-003 SEC-6 audit is written ad hoc in the endpoint, while the export audit uses an endpoint filter. That gives two audit approaches and no ADR for the audit convention.
- Recommended action: record an audit or logging convention, as GOV-1 implicit decision territory.

### A2. Export limits are policy constants in an Application handler
- File: Invoicing.Application/Invoices/ExportInvoices/ExportInvoicesQueryHandler.cs:15-16, 32-34, 72-76
- Rule: APP-3 / §5 (borderline). These checks are boundary validation and use-case limits from SPEC-002, not domain invariants, so §5 arguably permits them here.
- Explanation: whether the MaxRows and MaxRangeDays limits count as business policy or as input validation is not settled by the documents.
- Recommended action: the team should confirm where they belong (see Decisions).

### A3. Retrofit edits the sequence counter directly instead of using `IDocumentNumberSequence`
- File: Invoicing.Infrastructure/Data/DbInitializer.cs:54-61
- Rule: INF-2 / PER-7. ADR-005 decision 8 and C4 allow this.
- Explanation: Domain guards each assignment through `Invoice.AssignRetrofitNumber`, and the ADR decides the ordering. This duplicates the counter-advance logic in `DocumentNumberSequence`, so the two can drift apart.
- Recommended action: none required. Consider sharing the counter logic.

### A4. `IQueryable`/`DbContext` use stays inside Infrastructure (confirmation)
- File: Invoicing.Infrastructure/Export/InvoiceExportReader.cs:83
- Rule: PER-4, PER-5
- Explanation: this complies. Queries are private and untracked, and amounts come from Domain properties as ADR-004 decision 3 requires. One coupling risk: `InvoiceExportResult` carries a `Func<Stream,...>` delegate into Api, which is a behavioural contract rather than a plain DTO. No documented rule covers this.

## Pre-existing deviations observed (not introduced by this change)
The change touches these §10 items without making them worse:
- TST-6: `DateTime.UtcNow` in `Invoice.cs:14` and `RegisterPaymentCommandHandler.cs:21`.
- PER-6: cross-invoice payment-reference uniqueness is checked in the handler (`RegisterPaymentCommandHandler.cs:17`).
- ADR-004: `ExportCriteria` exposes the Domain `InvoiceStatus` (`ExportContracts.cs:15`).
- DOM-6: `Invoice.Customer` is an object reference.
- BND-3: create-invoice location.
- SEC: export runs without authentication.
- DEP-3: `using Invoicing.Application` at the root namespace.

## Decisions for the team
- The ownership of SPEC-002 export limits (Application validation or Domain/policy) is not stated in §5.
- There is no ADR for an audit or logging convention (GOV-1 cross-cutting). Two patterns now exist.
- `docs/evals/` (untracked) has no architectural impact.

## Counts
| Severity | Count |
|---|---|
| Critical | 0 |
| Important (High/Medium) | 1 |
| Advisory (Low/Info) | 4 |

Recommendation: the branch can merge architecturally once I1 is resolved or recorded in §10.
