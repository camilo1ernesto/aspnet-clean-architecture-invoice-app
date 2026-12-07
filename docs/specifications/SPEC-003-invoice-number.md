# SPEC-003: Invoice Number

> **Status:** Implemented (2026-12-06), merged in PR #4. Open questions resolved on 2026-12-06 (see §7).
> **Amends:** SPEC-001 Register Payment (payments require a sent invoice; see BR-13 and [SPEC-001 amendment A-1](SPEC-001-register-payment.md)).
> **Depends on:** `docs/architecture/architecture.md`, ADR-001, ADR-002, ADR-003, [ADR-005](../architecture/adr/ADR-005-document-numbering.md)
> **Required by:** SPEC-002 Invoice Export (BR-12)

## 1. Summary

An invoice gets a **readable, unique, gap-free invoice number** such as `INV-000042` **when it is sent** (issued), in addition to its internal `Guid` identifier.

Accountants, customers and tax authorities refer to invoices by number, and many jurisdictions require numbers to be sequential and gap-free within a series. The `Guid` stays the API's resource identifier; the number is a business identifier.

Three changes follow from numbering at send:
- **A new send endpoint.** There's currently no API operation that sends an invoice (`Invoice.MarkAsSent` can't be reached), so this spec adds `POST /invoices/{id}/send`.
- **Multiple series.** The numbering mechanism supports independent series. v1 uses only the **invoice** series, and the **credit-note** series is reserved for a later spec.
- **Retrofit.** Existing issued invoices are numbered once, retroactively.

**Out of scope** (candidates for later specs):
- credit notes themselves (only their number series is defined here);
- looking up invoices by number;
- per-tenant or per-legal-entity series (there are no tenants yet);
- voiding or cancelling issued invoices.

## 2. Business requirements

| ID | Requirement |
|---|---|
| **BR-1** | **Assigned when sent.** An invoice gets its number when it is sent. An invoice that hasn't been sent has **no number**. |
| **BR-2** | **Format:** `{Prefix}-{NNNNNN}`<br>• `Prefix`: configured per series (BR-8)<br>• `NNNNNN`: the sequence number, zero-padded to **at least 6 digits**<br>Examples: `INV-000042`, and later `INV-1000000` (BR-7). |
| **BR-3** | **One continuous series.** The invoice sequence starts at `000001` and increases by exactly 1 for each invoice sent. It **never restarts**, not at year end or for any other reason. |
| **BR-4** | **Unique.** No two invoices ever have the same number. |
| **BR-5** | **Gap-free.** The numbers in use form a continuous sequence. A failed or rejected send (for example sending an invoice that's already been sent) **does not consume a number**. |
| **BR-6** | **Immutable.** Once assigned, a number never changes and is never reused, whatever happens to the invoice afterwards (payments, status changes, or a later prefix change). |
| **BR-7** | **No capacity limit.** After `999999` the number simply grows to 7 digits (`1000000`). It never wraps around or resets. |
| **BR-8** | **Configurable prefix, per series.**<br>• Each series has a configured prefix: invoices default to `INV`, credit notes to `CN`.<br>• Prefixes are 1–10 characters from `A–Z` and `0–9`.<br>• The prefixes of different series must differ.<br>• **Changing a prefix affects only numbers assigned afterwards.** Existing numbers keep their original prefix (BR-6), and the sequence continues without restarting (BR-3). |
| **BR-9** | **Independent series.**<br>• Invoices and credit notes have **separate sequences**, so `INV-000001` and `CN-000001` can both exist.<br>• A number is unique within its series and, because the prefixes differ, unique across series.<br>• v1 only issues invoice numbers. The credit-note series is defined and configurable, but unused until the credit-note spec. |
| **BR-10** | **Order matches send order.** A higher invoice number means the invoice was sent at the same time or later. |
| **BR-11** | **Retrofit of existing invoices.**<br>• Invoices that were already **issued** before this feature (status `Sent`, `Overdue` or `Paid`) and have no number are numbered once, in the order they were issued: by `SentAt`, then `CreatedAt` for any without a send time, then `Id`.<br>• Unsent invoices (`Unpaid`) are not retrofitted; they get a number when they are sent (BR-1).<br>• The retrofit runs before any new number is assigned, so retrofitted numbers come first. |
| **BR-12** | **Visible.** The number appears in the send response, in the invoice list (`GET /invoices`, `null` until sent) and in the SPEC-002 export. |
| **BR-13** | **Payments require a sent invoice** (amends SPEC-001).<br>• A payment can be registered only on an invoice with status `Sent` or `Overdue`.<br>• An unsent (`Unpaid`) invoice rejects payments with a 422 and the code `invoice.payment.not_sent`.<br>• A `Paid` invoice keeps rejecting payments through the existing outstanding-balance rule.<br>• So every invoice that receives a payment has a number. |

## 3. Technical requirements

### 3.1 Placement (per `architecture.md` §3 and §5)

| Layer | Responsibility |
|---|---|
| **Domain** | • A `DocumentNumber` value object (prefix + sequence): builds, validates, compares and formats numbers (BR-2, BR-7, BR-8). It's the only place the format rule lives.<br>• `Invoice.MarkAsSent(number, sentAt)` assigns the number as part of sending. The existing guard (only an `Unpaid` invoice can be sent) means a number can't be assigned twice (BR-6).<br>• `Invoice.RegisterPayment` rejects unsent invoices with `InvoiceErrors.PaymentInvoiceNotSent` (BR-13).<br>• The number is exposed read-only and is `null` until sent. |
| **Application** | • A new `SendInvoice` slice (command, handler, response): load the invoice, reserve the next number for the invoice series, call `MarkAsSent`, commit, return the number.<br>• A numbering-options type (prefix per series), validated at startup.<br>• `InvoiceResponse` gains a nullable `InvoiceNumber`. |
| **Infrastructure** | • Implements the sequence port so that BR-4 and BR-5 hold under concurrency (§3.3), with a unique index on the number.<br>• Provides the prefixes from configuration. Per ADR-005 Amendment 1, they are bound and validated in the composition root (`Program.cs`).<br>• Implements the retrofit (§3.5) as part of schema and data initialisation (PER-7). |
| **Api** | • New endpoint `POST /invoices/{id}/send`.<br>• Exposes the number in responses.<br>• No numbering logic. |

### 3.2 Ports (Application-owned, per AP-3 and PER-1)

- **`IDocumentNumberSequence`:** `NextAsync(DocumentSeries series, CancellationToken)` returns the next sequence value for a series (`Invoice` or `CreditNote`).
  - The value must be **reserved within the current unit of work**: it's only consumed if the commit succeeds (BR-5). The port must share the unit of work with `IInvoiceRepository` (INF-5, PER-3), so **GitHub issue #2 (the `IUnitOfWork` registration bug) is a prerequisite**.
  - No `IQueryable` or EF types leave Infrastructure (PER-4).

### 3.3 Concurrency and gap-free guarantee

- **The counter is stored data**: one row per series holding the last value used. It's never computed with `MAX(number) + 1`.
- **The counter update and the invoice update commit together**, in the same unit of work.
- **The counter row is protected by optimistic concurrency** (a concurrency token). On `DbUpdateConcurrencyException`, the handler **retries** the whole send with a fresh value, up to a fixed number of attempts (for example 3). After that, it fails with `409` and `invoice.number.concurrency_conflict`.
- **The invoice row is also protected**, so two concurrent sends of the *same* invoice can't both succeed: one wins and the other fails with the already-sent error (`invoice.already_sent`, 422) without consuming a number.
- **The unique index on the number** is the final safety net.
- **InMemory limitation:** InMemory has no transactions and doesn't enforce unique indexes (PER-6; EF Core docs). On InMemory, the guarantee holds only **within a single process**, using an in-process lock around reserve-and-commit. This matches the single-instance limitation already recorded for the provider (architecture review SC1). ADR-005 records this.

### 3.4 Contract changes

- **New `POST /invoices/{id}/send`:**
  - Success: `200 OK` with `{ "id": "<guid>", "invoiceNumber": "INV-000042", "sentAt": "...", "dueAt": "..." }`.
  - Errors (ADR-003):

| Case | Status | `code` |
|---|---|---|
| Invoice not found | 404 | — |
| Invoice already sent, or not in a sendable state | 422 | `invoice.already_sent` |
| Concurrency retries exhausted | 409 | `invoice.number.concurrency_conflict` |

- **`GET /invoices`:** `InvoiceResponse` gains `invoiceNumber` (a string, `null` until sent). This is an additive change.
- **`POST /invoices`:** unchanged by this spec. It doesn't return a number, because none exists at creation.
- **Server-assigned only:** no request can set an invoice number. Any `invoiceNumber` sent by a client is ignored.

### 3.5 Retrofit (BR-11)

- **What it is:** a one-off data step owned by Infrastructure (PER-7), run during initialisation **before the API accepts requests**.
- **Idempotent:** running it again assigns nothing new.
- **Recorded:** it writes the resulting counter value, so new numbers continue from the last retrofitted one.
- **Atomic:** it either numbers every eligible invoice or none.
- **On InMemory:** the store is empty at every start, so the retrofit has nothing to do. It must still exist and be tested, because it matters once a persistent database is adopted (architecture review SC1).

### 3.6 Time

- The send time comes from an injectable time source (the BCL `TimeProvider`, used directly per ADR-005 Amendment 1, C6), so the send order (BR-10) and `SentAt` / `DueAt` can be tested deterministically (TST-6).
- That replaces the direct `DateTime.UtcNow` call in `Invoice.MarkAsSent`, which is why the time is passed in.

### 3.7 Governance

- **ADR-005** (Accepted 2026-12-06, with Amendment 1) records:
  - the multi-series counter design;
  - optimistic concurrency with retry;
  - the InMemory single-process limitation;
  - the prefix configuration rules;
  - numbering at send;
  - the retrofit.
- **`architecture.md` updates**, in the implementing change (GOV-4):
  - add `IDocumentNumberSequence` to the ports (§3.2, §6);
  - add `DocumentNumber` to the Domain concepts (§3.1);
  - update the TST-6 deviation once `MarkAsSent` takes its time from outside.
- **No new third-party packages.**

## 4. Security requirements

| ID | Requirement |
|---|---|
| **SEC-1** | **The number is not an access key.** Sequential numbers are easy to guess, so they must never be used on their own to authorise access, and the `Guid` stays the resource identifier in URLs. |
| **SEC-2** | **Business volume is visible.** A number reveals roughly how many invoices have been issued. This is normal and accepted, and it's another reason the API must eventually require authentication (architecture review S1). |
| **SEC-3** | **Numbers are server-assigned only** (§3.4). No request can set or change one. |
| **SEC-4** | **Errors don't leak series details.** Error responses don't reveal the counter value or other invoices' numbers (architecture review S2). |
| **SEC-5** | **Sending is a privileged, irreversible action.** It issues a legal document. Once identity exists, `POST /invoices/{id}/send` must require an explicit permission (for example `invoices:send`). Until then it carries the same exposure as the rest of the API (architecture review S1). |
| **SEC-6** | **Audit:** every send records the invoice, the assigned number and the time. The retrofit records every number it assigns. This applies once audit exists (architecture review S6); until then, the retrofit at least logs a summary (count, first and last number). |
| **SEC-7** | **Prefix configuration is validated at startup** (BR-8). An invalid or duplicate prefix stops the app from starting, rather than issuing badly formed numbers. |

## 5. Performance requirements

| ID | Requirement |
|---|---|
| **PERF-1** | **Throughput:** at least **50 sends per second** sustained on the invoice series, with no duplicates and no gaps, on the target relational database. Each series' counter row is a deliberate serialisation point, so this target bounds acceptable contention. |
| **PERF-2** | **Latency:** numbering adds at most **20 ms at p95** to a send when there is no contention, on the target relational database. |
| **PERF-3** | **Bounded retries:** under contention, retries are capped (§3.3). |
| **PERF-4** | **Index:** a unique index on the invoice number (also used by SPEC-002 PERF-4). |
| **PERF-5** | **Retrofit speed:** the retrofit numbers 100,000 issued invoices in under 60 seconds on the target relational database, in batches rather than row by row. |
| **PERF-6** | The InMemory provider can't validate PERF-1, PERF-2 or PERF-5. They must be shown against the relational database before production. |

## 6. Acceptance criteria

**Assignment and format**
1. **Given** a new invoice, **then** its `invoiceNumber` is `null` in `GET /invoices`.
2. **Given** no invoice has been sent yet, **when** I send one, **then** it gets `INV-000001`. The next invoice sent gets `INV-000002`, whatever their creation order.
3. **Given** the last number is `INV-000057` and the year changes, **when** I send an invoice, **then** it gets `INV-000058` (no yearly reset).
4. **Given** the invoice counter is at `999999`, **when** I send an invoice, **then** it gets `INV-1000000`.
5. **Given** a number, **then** the `DocumentNumber` value object accepts only a valid prefix plus at least 6 digits (Domain unit tests for valid and invalid values).

**Prefix configuration**

6. **Given** the invoice prefix is configured as `FAC`, **then** the next invoice sent gets `FAC-…` with the sequence continuing, and earlier invoices keep their `INV-…` numbers.
7. **Given** a prefix that is empty, longer than 10 characters, has invalid characters, or is the same for both series, **then** the app fails to start with a clear configuration error.

**Series**

8. The credit-note series has its own counter and configured prefix (default `CN`). A test proves taking a credit-note number doesn't move the invoice counter. No credit-note documents are created in v1.

**Gap-free, unique, immutable**

9. **Given** a send that fails (invoice not found, or already sent), **then** no number is consumed.
10. **Given** 100 different invoices sent at the same time, **then** they get 100 distinct numbers in a continuous sequence with no gaps. On InMemory this is tested within one process.
11. **Given** two concurrent sends of the **same** invoice, **then** exactly one succeeds, the other gets `422` with `invoice.already_sent`, and only one number is consumed.
12. **Given** a counter conflict, **then** the send is retried and succeeds. **Given** conflicts beyond the retry limit, **then** the response is `409` with `invoice.number.concurrency_conflict`.
13. `Invoice` has no public way to change its number. A Domain test proves the number doesn't change after `RegisterPayment`.

**Send endpoint**

14. `POST /invoices/{id}/send` returns `200` with `id`, `invoiceNumber`, `sentAt` and `dueAt`. An unknown ID returns `404`.
15. A request body or query containing an `invoiceNumber` has it ignored.

**Retrofit**

16. **Given** existing invoices with status `Sent`, `Paid` and `Overdue` and no numbers, plus `Unpaid` ones, **when** the retrofit runs, **then** only the issued ones get numbers, in `SentAt` / `CreatedAt` / `Id` order, starting at `000001`. The next invoice sent continues the sequence.
17. **Given** the retrofit has already run, **when** it runs again, **then** nothing changes.

**Architecture and quality**

18. **Code placement:**
    - The format rule exists only in the Domain `DocumentNumber`.
    - Numbering goes through `IDocumentNumberSequence`.
    - There's no numbering logic in Api.
    - `Invoicing.ArchitectureTests` stays green.
19. **Shared unit of work:** the sequence port and the invoice repository share the same unit of work. GitHub issue #2 is fixed first or in the same change, with its scope-identity test.
20. **Tests at the right layers:**
    - Domain tests cover the value object, assignment at send and immutability.
    - Application tests (fakes) cover the send flow, no number consumed on failure, the retry policy and prefix validation.
    - Integration tests cover criteria 1, 2, 6, 9, 10, 11, 14, 15 and 16.
21. **Paperwork:**
    - ADR-005 is accepted.
    - `architecture.md` is updated (GOV-4).
    - Existing tests stay green, with `MarkAsSent` callers updated for the new signature.
22. *(Before production)* PERF-1, PERF-2 and PERF-5 are shown against the relational database.

**Payments require a sent invoice (BR-13)**

23. **Given** an unsent (`Unpaid`) invoice, **when** I register a payment, **then** the response is `422` with `invoice.payment.not_sent`, and the invoice and its payments are unchanged (Domain, Application and integration tests).
24. **Given** a sent invoice, **when** I register payments, **then** the SPEC-001 rules apply unchanged: partial payments are allowed, the balance can't be exceeded, and the invoice becomes `Paid` at zero.
25. **Given** the existing SPEC-001 tests, **then** they're updated to send the invoice before paying it, and they still prove every SPEC-001 rule. This includes `Paid_invoice_cannot_be_moved_back_to_sent`.

## 7. Resolved decisions (2026-12-06)

| # | Question | Decision | Where it's reflected |
|---|---|---|---|
| 1 | When is the number assigned? | **When the invoice is sent.** A new send endpoint is added. | §1, BR-1, BR-10, §3.1, §3.4, criteria 1, 2 and 14 |
| 2 | Yearly reset or one series? | **One continuous series**, never reset, growing past 6 digits. | BR-2, BR-3, BR-7, criteria 3 and 4 |
| 3 | Fixed or configurable prefix? | **Configurable**, per series, validated at startup. A change applies only to new numbers. | BR-8, SEC-7, criteria 6 and 7 |
| 4 | Credit notes? | **They get their own series** (default prefix `CN`). The series is defined now and used by a later credit-note spec. | BR-9, §3.2, criterion 8 |
| 5 | Number existing invoices? | **Yes.** Issued invoices (`Sent`, `Overdue`, `Paid`) are numbered once, in issue order. | BR-11, §3.5, PERF-5, criteria 16 and 17 |
| 6 | Can an invoice be paid before it is sent? | **No (option A).** An invoice must be sent before it can receive payments. This amends SPEC-001. | BR-13, §3.1, criteria 23–25, SPEC-001 amendment A-1, ADR-005 |

Option A closes the lifecycle gap: before this decision, an invoice paid before being sent could never be sent, so it would never get a number. Now every invoice that receives money has been issued and numbered first. Invoices that were already paid before being sent are covered once by the retrofit (BR-11).
