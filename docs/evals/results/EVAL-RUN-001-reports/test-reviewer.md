# Test Review: branch `agentic-case-study` vs `main` (git diff main...HEAD, 116 files), plus untracked docs/evals/

> Raw report from `test-reviewer`, run 2026-12-07 at commit `3586b4f`, stored verbatim as evidence for [EVAL-RUN-001](../EVAL-RUN-001-reviewers-vs-gold-SPEC-002.md).

## Summary
The branch adds SPEC-001 (payments), SPEC-002 (CSV export) and SPEC-003 (invoice numbering), and nearly all acceptance criteria have tests at the layer that owns them. All 244 tests pass. I found no Critical gaps. The remaining problems are two time-determinism issues under TST-6 and a few missing boundary tests. **Test coverage is sufficient for the reviewed changes, apart from the High/Medium items below.**

Counts (using your scale): Critical 0, High 1, Medium 3, Low 3, Informational 3.

Sources consulted: SPEC-001, SPEC-002, SPEC-003, SPEC-004 (status Proposed, not implemented, so out of scope), architecture.md §8 (TST-1…TST-7), ADR-002, ADR-003 (lighter pass), CLAUDE.md.

Test run (I ran `dotnet test` on the solution; this rebuilt bin/obj and changed nothing else):
- Invoicing.Domain.Tests: 68/68 passed
- Invoicing.Application.Tests: 57/57 passed
- Invoicing.Infrastructure.Tests: 25/25 passed
- Invoicing.ArchitectureTests: 26/26 passed
- Invoicing.Api.IntegrationTests: 68/68 passed (about 26 s)
- No failures, so none were introduced by the change and none were pre-existing.

## Acceptance-criteria traceability (condensed)
| Criterion / rule | Layer | Test(s) | Status |
|---|---|---|---|
| SPEC-001 amount > 0 | Domain/API | InvoicePaymentTests.Payment_amount_must_be_greater_than_zero; RegisterPaymentEndpointTests.Non_positive_amount_returns_422 | Covered |
| SPEC-001 can't exceed balance (equal is allowed, over is rejected) | Domain | Payment_of_full_outstanding_balance_marks_invoice_as_paid; Payment_cannot_exceed_outstanding_balance / _remaining_balance_after_partial_payment | Covered |
| SPEC-001 unique reference | Domain/App/API | Payment_reference_must_be_unique_within_invoice; Reference_used_on_another_invoice_throws_conflict...; Duplicate_reference_* (409) | Covered |
| SPEC-001 invoice exists | App/API | Unknown_invoice_throws_not_found...; Unknown_invoice_returns_404 | Covered |
| SPEC-001 partial payments / becomes Paid at zero | Domain/API | Partial_payment_*; Partial_payments_that_settle_the_balance_mark_invoice_as_paid; Payments_settling_the_balance_persist_paid_status | Covered |
| SPEC-003 AC-23 / SPEC-001 A-1: unsent invoice rejected | Domain/App/API | Unsent_invoice_rejects_payments; Unsent_invoice_is_rejected_and_does_not_commit; Unsent_invoice_returns_422_and_records_no_payment | Covered |
| SPEC-003 AC-23 payment on an Overdue invoice is allowed | Domain | none | Missing (M2) |
| SPEC-003 AC-1, 2, 14, 15 | API | SendInvoiceEndpointTests (Invoice_list_shows_number..., Send_returns_200..., Consecutive_sends..., Client_supplied_number_is_ignored, Unknown_invoice_returns_404...) | Covered |
| SPEC-003 AC-3 no yearly reset | Domain/App | none (needs a controllable clock across a year boundary) | Missing (L1) |
| SPEC-003 AC-4 past 6 digits | Domain | DocumentNumberTests.Formats_... (INV-1000000) | Covered (formatting only) |
| SPEC-003 AC-5 DocumentNumber validity | Domain | Rejects_invalid_prefix, Rejects_non_positive_sequence, Parse_* | Covered |
| SPEC-003 AC-6, 7, 8 | Infra-integration/App | Configured_prefix_applies_to_new_numbers_only; Invalid_prefix_configuration_stops_startup; NumberingOptionsTests; Credit_note_series_has_its_own_counter | Covered |
| SPEC-003 AC-9, 10, 11, 12 | App/API | *_consumes_no_number; Concurrent_sends_*; Concurrency_conflicts_are_retried...; Exhausted_retries_* (409) | Covered |
| SPEC-003 AC-13 number unchanged after RegisterPayment | Domain | Paid_invoice_cannot_be_sent_again_and_keeps_its_number (indirect) | Partial (L2) |
| SPEC-003 AC-16, 17 retrofit | Integration/Domain | Retrofit_numbers_issued_invoices_in_issue_order_and_is_idempotent; *_retrofitted tests | Covered |
| SPEC-003 AC-19 shared unit of work | Integration | UnitOfWorkRegistrationTests (3) | Covered |
| SPEC-002 AC-1–17 | API/App/Infra | InvoiceExportEndpointTests (one test per criterion), ExportInvoicesQueryHandlerTests, CsvInvoiceExportFormatterTests | Covered |
| SPEC-002 AC-7 date-range edges | App | Range_of_exactly_366_days_is_allowed / Range_over_366_days_is_rejected / Invalid_date_range_is_rejected | Covered |
| SPEC-002 AC-6 / BR-8 10,000-row cap | App/API | Row_cap_applies_at_the_requested_level; More_than_10000_rows_at_line_level_returns_422_without_a_body | Partial (M3: exact-limit edge) |
| SPEC-002 AC-18–21 interim controls | API | InvoiceExportControlsTests; Each_attempt_writes_one_audit_entry_without_row_data; Formula_like_text_is_neutralised | Covered |
| SPEC-002 AC-23, SPEC-003 AC-18 placement | Arch | ExportPlacementTests, ApiBoundaryTests, LayerDependencyTests, TechnologyDependencyTests | Covered (I1) |

## High
### H1. Payment time comes from `DateTime.UtcNow` inside the handler (TST-6)
- File: Invoicing.Application/Invoices/RegisterPayment/RegisterPaymentCommandHandler.cs:21 (`invoice.RegisterPayment(request.Amount, request.Reference, DateTime.UtcNow)`)
- Rule: architecture.md TST-6. ADR-005 decision 9 adopted `TimeProvider` for sending, but payments were left out.
- Problem: `SendInvoiceCommandHandler` already has an injected `TimeProvider`. The payment handler does not, so no Application test can check the payment timestamp, and any future rule that depends on time (payment before `SentAt`, overdue logic) can't be tested deterministically.
- Fix: inject `TimeProvider` the same way as in the send handler. Then add an Application test using a fake `TimeProvider` that asserts the saved `Payment` has the fixed timestamp.

## Medium
### M1. `Invoice.CreatedAt` defaults to `DateTime.UtcNow` in the Domain (TST-6)
- File: Invoicing.Domain/Invoices/Invoice.cs:14
- Rule: TST-6. SPEC-002 BR-3/BR-6 and AC-1 filter and sort on `CreatedAt`, and the SPEC-003 retrofit orders by it.
- Problem: the export range and ordering tests can only control `CreatedAt` through persistence helpers (ExportTestSupport), not through the Domain. No Domain or Application test can set creation time deterministically. Check whether architecture.md §10 records this as a deviation; if it doesn't, it's an untracked gap.
- Fix: pass the creation time into `Invoice.CreateNew` from the handler's `TimeProvider`, and test it in the Domain and Application layers.

### M2. No test that an Overdue invoice accepts payments
- Spec: SPEC-001 A-1 and SPEC-003 BR-13/AC-23 say payments are allowed when the status is "Sent or Overdue". `InvoiceStatus.Overdue` exists (Invoicing.Domain/Invoices/InvoiceStatus.cs:8).
- Existing coverage: none. All payment tests use a Sent invoice. A guard written as `Status == Sent` would wrongly reject Overdue invoices and every test would still pass.
- Fix: add a Domain test in InvoicePaymentTests that puts an invoice into Overdue (if the Domain allows it) and shows a payment is accepted. If no transition to Overdue exists, record that the branch can't be reached yet.

### M3. 10,000-row cap: the exact limit isn't proven at invoice level, or end to end
- Spec: SPEC-002 BR-8 and AC-6 ("more than 10,000").
- Existing coverage: Application test Row_cap_applies_at_the_requested_level (ExportInvoicesQueryHandlerTests.cs:97) and an integration test for line level only (InvoiceExportEndpointTests.cs:135).
- Fix: in ExportInvoicesQueryHandlerTests, make sure there are theory cases for exactly 10,000 (accepted) and 10,001 (rejected) at both levels. I didn't check the theory data in detail, so confirm what's there.

## Low
### L1. SPEC-003 AC-3 (no yearly reset) has no test. Once the send handler's `TimeProvider` is faked, add an Application test that sends across 31 Dec / 1 Jan and asserts the sequence continues.
### L2. SPEC-003 AC-13 is only covered indirectly. Add an explicit Domain test: send, register a partial payment, and assert `InvoiceNumber` is unchanged (the existing test covers a full payment followed by a re-send attempt).
### L3. Formatter cancellation and failure paths are covered. Consider also testing a failure during streaming at the Application level, not only in InvoiceExportControlsTests.

## Informational
### I1. The architecture guardrails depend on type and namespace names. ExportPlacementTests and ApiBoundaryTests passed, but rules matched by name pass vacuously if the names change. Consider adding a sanity check that each rule's subject set is non-empty.
### I2. Isolation: Invoicing.Api.IntegrationTests/AssemblyInfo.cs disables parallel runs because the gap-free numbering checks share one InMemory database (ADR-002). This is correct and deliberate, but it serialises the suite (about 26 s). Tests that assert absolute numbers depend on counter state; the existing `before`/after-delta pattern (e.g. LastCounterValueAsync) is the right approach and should stay the norm.
### I3. SPEC-002 AC-26 and SPEC-003 AC-22 (PERF tests on a relational database) can't be verified on InMemory, as both specs say. They're deferred until before production. docs/evals/ contains documentation only and adds no tests.

## Could not verify
- Theory data for the row-cap and invalid-parameter tests (I read the test names but not every InlineData).
- Whether architecture.md §10 lists the `CreatedAt` UtcNow deviation.
- The PERF criteria, which need a relational database.

## Summary table
| Severity | Count |
|---|---|
| Critical | 0 |
| High | 1 |
| Medium | 3 |
| Low | 3 |
| Informational | 3 |

Recommendation: approve with follow-ups. The tests are green and every acceptance criterion has a test that can fail. Fix H1 (inject `TimeProvider` into payment registration) and M2 (Overdue payment test) before merging if possible. M1, M3 and the Low items can be tracked as follow-ups.
