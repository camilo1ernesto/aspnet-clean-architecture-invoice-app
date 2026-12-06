# SPEC-002: Invoice Export

> **Status:** Draft, for review
> **Depends on:** `docs/architecture/architecture.md`, ADR-001, ADR-002, ADR-003
> **Note:** this spec is more detailed than SPEC-001 on purpose. Export is the first feature that sends bulk financial data outside the system, so the security and performance rules have to be explicit.

## 1. Summary

Authorised users can download invoices matching a set of filters as a **CSV file**. Finance staff and accountants can use it for reconciliation, reporting, or import into accounting tools.

```
GET /invoices/export?format=csv&status=&customerId=&createdFrom=&createdTo=
→ 200 text/csv (attachment)
```

**Out of scope for v1** (candidates for later specs):
- PDF export of a single invoice;
- XLSX;
- one row per invoice line;
- scheduled or emailed exports;
- background jobs for large exports.

## 2. Business requirements

| ID | Requirement |
|---|---|
| **BR-1** | A user can export the invoices that match the filters they choose. |
| **BR-2** | Filters, combined with AND, and all optional except the date range:<br>• `status`: one or more of `Unpaid`, `Sent`, `Paid`, `Overdue`<br>• `customerId`<br>• creation date range `createdFrom` (inclusive) to `createdTo` (exclusive), in UTC |
| **BR-3** | **The date range is required** and can be at most **366 days**. That keeps every export bounded and is the usual period for financial reporting. |
| **BR-4** | **One row per invoice**, with these columns in this order: `InvoiceId`, `CustomerName`, `CreatedAtUtc`, `SentAtUtc`, `DueAtUtc`, `Status`, `LineCount`, `TotalAmount`, `AmountPaid`, `OutstandingBalance`. |
| **BR-5** | **Money values must match the Domain exactly.** `TotalAmount`, `AmountPaid` and `OutstandingBalance` must equal the values `Invoice` calculates. Export must never use its own formula. |
| **BR-6** | **Rows are sorted** by `CreatedAtUtc` ascending, then by `InvoiceId`, so the same request always returns the same file. |
| **BR-7** | **No matches** returns a valid file containing only the header row. That isn't an error. |
| **BR-8** | **Maximum 10,000 rows.** A larger result is rejected, and the user is told to narrow the filters. There's no silent truncation, because a partial financial export without warning is worse than no export. |
| **BR-9** | **No contact data.** Customer email and other contact details are **not** exported. Only the minimum needed to identify the customer is included. |
| **BR-10** | **Unsent invoices** have empty `SentAtUtc` and `DueAtUtc` cells, not the `0001-01-01` default (see `architecture.md` §10). |

## 3. Technical requirements

### 3.1 Placement (per `architecture.md` §3 and §5)

| Layer | Responsibility |
|---|---|
| **Domain** | Calculated values only (BR-5). No new behaviour needed. If a filter rule turns out to be a business rule, it goes here. |
| **Application** | `ExportInvoicesQuery` slice (`Invoices/ExportInvoices/`):<br>• validates the filter criteria (BR-2, BR-3);<br>• gets rows through a read port;<br>• enforces BR-8;<br>• passes rows to a formatter port.<br>Defines the `InvoiceExportRow` DTO and the ports. |
| **Infrastructure** | Implements the read port with EF Core, and implements `IInvoiceExportFormatter` for CSV. |
| **Api** | Binds query parameters, calls `IMediator.Send`, and writes the stream to the response with the right headers. Contains no formatting and no business logic. |

### 3.2 Ports (Application-owned, per AP-3 and PER-1)

- **Read port** (`IInvoiceExportReader` or a new method on a read-side port):
  - returns `IAsyncEnumerable<InvoiceExportRow>` for given criteria, plus a count;
  - takes a `CancellationToken` (APP-7);
  - **no `IQueryable` leaves Infrastructure** (PER-4).
- **`IInvoiceExportFormatter`:** given a format and rows, writes to a `Stream`. CSV is the only implementation in v1. New formats are new adapters, with no change to Application.

### 3.3 Read path
- **No tracking** (PER-5) and projection to the row DTO. Never load full aggregates with `Include` for the whole result.
- **The money values must use the Domain's formula** (BR-5). Either:
  - (a) materialise lightweight aggregates in batches and read `Invoice`'s calculated properties; or
  - (b) project in the query, with a test proving the results equal the Domain values for the same data.

  Option (a) is the default. Choosing (b) must be justified in the ADR.

### 3.4 CSV format (RFC 4180)
- UTF-8 **with** BOM (so Excel opens it correctly), CRLF line endings, a header row, and comma separators.
- Cells containing quotes, commas or line breaks are wrapped in quotes, with inner quotes doubled.
- Number and date formatting uses the **invariant culture**:
  - amounts with `.` as the decimal separator and no thousands separator, written exactly as stored;
  - dates in ISO-8601 UTC (`yyyy-MM-ddTHH:mm:ssZ`).
- **Formula-injection protection:** see SEC-5.

### 3.5 HTTP contract (Api)
- **Success:** `200 OK`, with:
  - `Content-Type: text/csv; charset=utf-8`;
  - `Content-Disposition: attachment; filename="invoices-<createdFrom>-<createdTo>.csv"`, where the filename is built by the server only;
  - `Cache-Control: no-store`.
- **Errors:** handled through the ADR-003 convention:

| Case | Status | `code` |
|---|---|---|
| Missing or invalid date range, range > 366 days | 422 | `export.invalid_date_range` / `export.range_too_large` |
| Unknown `status` or `format` value | 422 | `export.invalid_filter` / `export.unsupported_format` |
| More than 10,000 matching rows | 422 | `export.too_many_rows` |
| Malformed query string (e.g. non-GUID `customerId`) | 400 | framework default |
| Not authenticated / not authorised | 401 / 403 | — |

- **Response streaming:** validation and the row count happen **before** the first byte is written. A request that fails BR-8 gets a proper 422, never a half-written `200`.
- **Client disconnect:** the `CancellationToken` stops the query and the write.

### 3.6 Governance
- **New ADR required** (GOV-1): export format and streaming strategy, the location of the formatter adapter, and the choice between options (a) and (b) in §3.3.
- **No new third-party packages for CSV.** A hand-written RFC 4180 writer is enough. Any library (for example for XLSX later) needs its own explanation (`CLAUDE.md`).
- **`architecture.md`:** add the new read port to §3.2 and §6 in the same change (GOV-4).

## 4. Security requirements

> **Prerequisite:** the solution has **no authentication today** (`docs/architecture-review.md`, finding S1). SEC-1 to SEC-3 need the identity/authorisation ADR. **Until that exists, this endpoint must not be deployed outside a trusted environment.**

| ID | Requirement |
|---|---|
| **SEC-1** | The endpoint requires an authenticated caller. |
| **SEC-2** | The caller needs an explicit permission (for example the `invoices:export` policy, applied with `RequireAuthorization`). Being able to read invoices isn't enough. |
| **SEC-3** | Rows are limited to invoices the caller may access (tenant or customer scope), applied **in the query**, not filtered afterwards. A `customerId` outside the caller's scope returns an empty file or 404, never another tenant's data. |
| **SEC-4** | Only the BR-4 columns are exported (BR-9). Internal fields are excluded. |
| **SEC-5** | **CSV formula-injection protection.** `CustomerName` and any other free text are controlled by users. A cell starting with `=`, `+`, `-`, `@`, tab or carriage return gets a single quote added at the front, so spreadsheet tools don't run it as a formula (OWASP CSV Injection). This applies to every text cell. |
| **SEC-6** | Error responses contain no data from rows or other tenants. Messages are generic, with a stable `code` (fixes review finding S2 for this endpoint). |
| **SEC-7** | **Audit:** every export attempt, successful or rejected, records user, time, filters, row count and outcome. The audit log never contains row contents. |
| **SEC-8** | **Rate limiting:** a per-user limit on the endpoint (for example 5 exports per minute, applied with `RequireRateLimiting`) prevents bulk scraping and resource abuse. |
| **SEC-9** | `Cache-Control: no-store`, so files aren't cached by proxies or browsers. The filename is built by the server only, never from user input. |
| **SEC-10** | Logs never contain exported data. Only the filters and counts are logged. |

## 5. Performance requirements

| ID | Requirement |
|---|---|
| **PERF-1** | **Streaming:** memory use is roughly constant whatever the row count. Rows are read and written in batches; the full result is never held in memory or in a single string. |
| **PERF-2** | **Latency target:** p95 ≤ **2 s to the first byte** and ≤ **5 s total** for a 10,000-row export, measured against the **target relational database**. The InMemory provider can't validate this (EF Core docs: not optimised for performance). |
| **PERF-3** | One count query plus one streaming query (or a fixed number of batch queries). No query per row. |
| **PERF-4** | **Required indexes** on the relational database: `(TenantId, CreatedAtUtc, Id)` for filtering and sorting, plus `CustomerId` and `Status`. Recorded with the persistence ADR. |
| **PERF-5** | The 366-day limit (BR-3) and 10,000-row cap (BR-8) keep the worst case bounded. Raising either needs a new spec, likely with asynchronous export. |
| **PERF-6** | Exports don't block other requests. Everything is async from database to response, and the rate limiting (SEC-8) prevents export from starving interactive traffic. |

## 6. Acceptance criteria

**Functional**
1. **Given** invoices inside and outside a date range, **when** I export that range, **then** only invoices with `createdFrom ≤ CreatedAt < createdTo` appear, sorted by `CreatedAtUtc` then `InvoiceId`.
2. **Given** `status=Paid&status=Sent`, **then** only invoices with those statuses appear. **Given** `customerId=X`, **then** only X's invoices appear.
3. **Given** an invoice with partial payments, **then** its `TotalAmount`, `AmountPaid` and `OutstandingBalance` equal the corresponding `Invoice` properties exactly.
4. **Given** no matching invoices, **then** the response is `200` with only the header row.
5. **Given** an unsent invoice, **then** `SentAtUtc` and `DueAtUtc` are empty.
6. **Given** more than 10,000 matches, **then** the response is `422` with `export.too_many_rows` and no file body.
7. **Given** a missing date range, a range over 366 days, or `createdFrom ≥ createdTo`, **then** the response is `422` with the matching `code`.
8. **Given** an unknown `format` or `status`, **then** the response is `422`. **Given** a non-GUID `customerId`, **then** the response is `400`.

**Format**

9. The response has `text/csv; charset=utf-8`, an `attachment` disposition with the server-built filename, and `Cache-Control: no-store`.
10. The file starts with a UTF-8 BOM, uses CRLF, and has the BR-4 header in order. A customer name containing `,`, `"` or a line break round-trips correctly through an RFC 4180 parser.
11. Amounts and dates use invariant formatting, whatever the server's culture. A test runs under a culture such as `de-DE` to prove it.

**Security**

12. A customer named `=HYPERLINK("http://x")` (and names starting with `+`, `-`, `@`, tab or CR) is exported with a leading `'`.
13. *(Once identity exists)* an anonymous request gets `401`, and a user without `invoices:export` gets `403`.
14. *(Once identity exists)* a user can't export another tenant's invoices, even by passing their `customerId`.
15. Every attempt produces exactly one audit entry with user, filters, row count and outcome, and no row data.
16. Going over the rate limit returns `429`.

**Architecture and quality**

17. **Code placement:**
    - No CSV or formatting code in Api or Domain.
    - No `IQueryable` or EF types outside Infrastructure.
    - The handler is `internal`, and contracts use primitives or DTOs.
    - `Invoicing.ArchitectureTests` stays green.
18. **Tests at the right layers:**
    - Application tests (fakes) cover criteria validation, BR-8 and the call to the formatter.
    - Integration tests cover criteria 1–12.
    - CSV formatter tests cover escaping and injection. Placing them in a new `Invoicing.Infrastructure.Tests` project means updating ADR-002.
19. **Paperwork:** the export ADR is written and `architecture.md` is updated (GOV-1, GOV-4). All existing tests stay green.
20. *(Before production)* PERF-2 is shown against the relational database with 10,000 invoices.

## 7. Open questions

1. **Currency.** The model has no currency (`architecture.md` §9 item 8). Should the export include a `Currency` column now, as a fixed configured value, or wait for a Money ADR?
2. **Invoice number.** Accountants usually need a readable sequential number, not a GUID. Should that be a prerequisite spec?
3. **Line-level export.** Is one row per invoice line needed in v1, or is it a later spec?
4. **Shipping before authentication.** Ship behind a feature flag before the identity ADR, or block the feature until S1 is fixed?
5. **Limits.** Confirm the 10,000-row and 366-day limits fit how the business actually uses exports.
