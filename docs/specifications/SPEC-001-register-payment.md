# SPEC-001: Register Payment

> **Status:** Implemented (2026-11-26), commits 291b5ec and a2f5a83.
> **Amended by:** [SPEC-003 Invoice Number](SPEC-003-invoice-number.md) (amendment A-1: payments require a sent invoice).
> **Depends on:** `docs/architecture/architecture.md`, ADR-001, ADR-002, ADR-003

POST /invoices/{invoiceId}/payments

Business Rules

- Invoice must exist.
- Payment amount must be > 0.
- Payment cannot exceed outstanding balance.
- Payment reference must be unique.
- Invoice must have been sent (amendment A-1).
- Partial payments are permitted.
- Invoice becomes paid once outstanding balance is zero.

Architecture

- Domain owns business rules.
- Application coordinates the use case.
- Infrastructure owns persistence.
- API handles HTTP concerns.

Testing

- Domain unit tests.
- Application/use-case tests.
- Integration test.
- Existing tests remain green.

Amendments

- A-1 (2026-12-06, from SPEC-003 Invoice Number, BR-13): a payment can only be registered on an invoice that has been sent (status Sent or Overdue). An unsent (Unpaid) invoice rejects payments with 422 and code invoice.payment.not_sent. Reason: invoice numbers are assigned when an invoice is sent, and a paid invoice can't be sent, so an invoice paid before sending would never get a number. All other rules above are unchanged.
