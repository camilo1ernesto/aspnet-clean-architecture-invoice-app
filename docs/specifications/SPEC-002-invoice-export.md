# SPEC-002: Invoice Export

> **Status:** Implemented (2026-12-06), per [PL-001](../plans/PL-001-SPEC-002-invoice-export.md). Open questions resolved on 2026-12-06 (see §7).
> **Depends on:** `docs/architecture/architecture.md`, ADR-001, ADR-002, ADR-003, [ADR-004](../architecture/adr/ADR-004-invoice-export.md)
> **Prerequisite:** [SPEC-003 Invoice Number](SPEC-003-invoice-number.md). It must be delivered before or together with this spec (BR-12).
> **Note:** this spec is more detailed than SPEC-001 on purpose. Export is the first feature that sends bulk financial data outside the system, so the security and performance rules have to be explicit.

## 1. Summary

Users can download invoices matching a set of filters as a **CSV file**, either **one row per invoice** or **one row per invoice line**. Finance staff and accountants can use it for reconciliation, reporting, or import into accounting tools.

```
GET /invoices/export?format=csv&level=invoice|line&status=&customerId=&createdFrom=&createdTo=
→ 200 text/csv (attachment)
```

**Out of scope for v1** (candidates for later specs):
- PDF export of a single invoice;
- XLSX;
- scheduled or emailed exports;
- background jobs for large exports;
- multi-currency (see BR-11).

## 2. Business requirements

| ID | Requirement |
|---|---|
| **BR-1** | A user can export the invoices that match the filters they choose. |
| **BR-2** | Parameters, with filters combined with AND:<br>• `level`: `invoice` (default) or `line` (BR-4, BR-4a)<br>• `status` (optional): one or more of `Unpaid`, `Sent`, `Paid`, `Overdue`<br>• `customerId` (optional)<br>• creation date range `createdFrom` (inclusive) to `createdTo` (exclusive), in UTC (required, BR-3) |
| **BR-3** | **The date range is required** and can be at most **366 days**. That keeps every export bounded and is the usual period for financial reporting. *(Confirmed.)* |
| **BR-4** | **Invoice level (`level=invoice`): one row per invoice**, with these columns in this order: `InvoiceNumber`, `InvoiceId`, `CustomerName`, `CreatedAtUtc`, `SentAtUtc`, `DueAtUtc`, `Status`, `Currency`, `LineCount`, `TotalAmount`, `AmountPaid`, `OutstandingBalance`. |
| **BR-4a** | **Line level (`level=line`): one row per invoice line**, with these columns in this order: `InvoiceNumber`, `InvoiceId`, `CustomerName`, `CreatedAtUtc`, `Status`, `Currency`, `LineNumber`, `Description`, `Quantity`, `UnitPrice`, `LineTotal`.<br>• `LineNumber` starts at 1 and follows the order the lines were added to the invoice.<br>• `LineTotal` equals `InvoiceItem.TotalPrice`.<br>• **Invoice-level amounts (`TotalAmount`, `AmountPaid`, `OutstandingBalance`) are not repeated on line rows**, so summing a column in a spreadsheet never double-counts. |
| **BR-5** | **Money values must match the Domain exactly.** `TotalAmount`, `AmountPaid`, `OutstandingBalance` and `LineTotal` must equal the values `Invoice` and `InvoiceItem` calculate. Export must never use its own formula. |
| **BR-6** | **Rows are sorted** by `CreatedAtUtc` ascending, then by `InvoiceId`, then (at line level) by `LineNumber`, so the same request always returns the same file. |
| **BR-7** | **No matches** returns a valid file containing only the header row. That isn't an error. |
| **BR-8** | **Maximum 10,000 rows in the file**, counted as invoices at invoice level and as lines at line level. A larger result is rejected, and the user is told to narrow the filters. There's no silent truncation, because a partial financial export without warning is worse than no export. *(Confirmed.)* |
| **BR-9** | **No contact data.** Customer email and other contact details are **not** exported. Only the minimum needed to identify the customer is included. |
| **BR-10** | **Unsent invoices** have empty `SentAtUtc` and `DueAtUtc` cells, not the `0001-01-01` default (see `architecture.md` §10). |
| **BR-11** | **Currency.** Every row has a `Currency` column with an ISO 4217 code (for example `EUR`). The Domain has no currency yet (`architecture.md` §9 item 8), so in v1 the value is **one system-wide configured currency** (ADR-004). When a Money ADR introduces currency on the invoice, the column must take its value from the invoice, with no change to the file layout. |
| **BR-12** | **Invoice number.** `InvoiceNumber` is the readable sequential number defined by **SPEC-003 Invoice Number**. Numbers are assigned **when an invoice is sent** (SPEC-003 BR-1), so **unsent invoices have an empty `InvoiceNumber` cell**. This spec depends on SPEC-003; until it is delivered, the export can't satisfy BR-4 and BR-4a. |

## 3. Technical requirements

### 3.1 Placement (per `architecture.md` §3 and §5)

| Layer | Responsibility |
|---|---|
| **Domain** | Calculated values only (BR-5). No new behaviour needed for export. The invoice number belongs to SPEC-003. |
| **Application** | `ExportInvoicesQuery` slice (`Invoices/ExportInvoices/`):<br>• validates the parameters (BR-2, BR-3);<br>• gets rows through a read port;<br>• enforces BR-8;<br>• passes rows to a formatter port.<br>Defines the `InvoiceExportRow` and `InvoiceLineExportRow` DTOs, the ports, and a configuration abstraction for the currency (BR-11). |
| **Infrastructure** | Implements the read port with EF Core, implements `IInvoiceExportFormatter` for CSV, The currency setting is bound in the composition root (ADR-004 Amendment 1). |
| **Api** | Binds query parameters, applies the feature flag and interim controls (§4), calls `IMediator.Send`, and writes the stream to the response with the right headers. Contains no formatting and no business logic. |

### 3.2 Ports (Application-owned, per AP-3 and PER-1)

- **Read port** (`IInvoiceExportReader`):
  - returns `IAsyncEnumerable<…>` rows for the given criteria and level, plus a row count;
  - takes a `CancellationToken` (APP-7);
  - **no `IQueryable` leaves Infrastructure** (PER-4).
- **`IInvoiceExportFormatter`:** given a format, a level and rows, writes to a `Stream`. CSV is the only implementation in v1. New formats are new adapters, with no change to Application.
- **Currency setting:** an Application-owned options type (for example `ExportOptions.Currency`), validated at startup as a 3-letter ISO 4217 code. The app fails to start if it's missing or invalid.

### 3.3 Read path
- **No tracking** (PER-5). Never load full aggregates with `Include` for the whole result.
- **The money values must use the Domain's formula** (BR-5). ADR-004 chooses option (a): materialise invoices with their items in batches (no tracking, ordered by the BR-6 key) and read the Domain's calculated properties. Option (b), projecting in the query, is allowed later only with a test proving the results equal the Domain values.
- **Line numbering** (BR-4a) needs a stable order of lines within an invoice. If the current model can't guarantee one, SPEC-003 or this spec's implementation must add an explicit position to `InvoiceItem`. That's a Domain change and needs a test.

### 3.4 CSV format (RFC 4180)
- UTF-8 **with** BOM (so Excel opens it correctly), CRLF line endings, a header row, and comma separators.
- Cells containing quotes, commas or line breaks are wrapped in quotes, with inner quotes doubled.
- Number and date formatting uses the **invariant culture**:
  - amounts with `.` as the decimal separator and no thousands separator, written exactly as stored;
  - quantities as integers;
  - dates in ISO-8601 UTC (`yyyy-MM-ddTHH:mm:ssZ`).
- **Formula-injection protection:** see SEC-5.

### 3.5 HTTP contract (Api)
- **Success:** `200 OK`, with:
  - `Content-Type: text/csv; charset=utf-8`;
  - `Content-Disposition: attachment; filename="invoices-<level>-<createdFrom>-<createdTo>.csv"`, where the filename is built by the server only;
  - `Cache-Control: no-store`.
- **Errors:** handled through the ADR-003 convention:

| Case | Status | `code` |
|---|---|---|
| Missing or invalid date range, range > 366 days | 422 | `export.invalid_date_range` / `export.range_too_large` |
| Unknown `status`, `level` or `format` value | 422 | `export.invalid_filter` / `export.unsupported_format` |
| More than 10,000 rows in the file | 422 | `export.too_many_rows` |
| Malformed query string (e.g. non-GUID `customerId`) | 400 | framework default |
| Feature disabled (§4, ISC-1) | 404 | — |
| Rate limit exceeded | 429 | — |
| *(Once identity exists)* not authenticated / not authorised | 401 / 403 | — |

- **Response streaming:** validation and the row count happen **before** the first byte is written. A request that fails BR-8 gets a proper 422, never a half-written `200`.
- **Client disconnect:** the `CancellationToken` stops the query and the write.

### 3.6 Governance
- **ADR-004** (Accepted 2026-12-06) records the export decisions: format and streaming, formatter location, read-path option (a), the currency source, and the interim security controls for shipping before authentication.
- **No new third-party packages for CSV.** A hand-written RFC 4180 writer is enough. Any library (for example for XLSX later) needs its own explanation (`CLAUDE.md`).
- **`architecture.md`:** in the change that implements this spec (GOV-4):
  - add the new read port to §3.2 and §6;
  - record "export ships without authentication" as a §10 deviation referencing ADR-004 (GOV-5).

## 4. Security requirements

> **Decision (2026-12-06): ship before authentication.** The solution has no authentication yet (`docs/architecture-review.md`, finding S1). The export will ship before the identity ADR, with the **interim security controls** below. **SEC-1 to SEC-3 are deferred**, not dropped: they become mandatory, with no further decision needed, in the change that introduces identity. The risk is accepted and recorded in ADR-004.

### 4.1 Interim security controls (mandatory until identity exists)

| ID | Requirement |
|---|---|
| **ISC-1** | **Feature flag, off by default.** The endpoint is only mapped when a configuration flag (for example `Features:InvoiceExport`) is `true`. It defaults to `false` in every environment, so it must be turned on deliberately. When disabled, the route returns 404. |
| **ISC-2** | **Trusted networks only.** The flag may be enabled only where the API is reachable from a trusted network (internal network, VPN or an authenticating gateway). This is an operational requirement and must be stated in the deployment notes. |
| **ISC-3** | **Rate limiting by client IP** (for example 5 exports per minute per IP, through `AddRateLimiter` / `RequireRateLimiting`). It replaces per-user limiting (SEC-8) until users exist. |
| **ISC-4** | **Audit by client IP:** every attempt is audited as in SEC-7, recording the client IP and `"anonymous"` as the actor. |
| **ISC-5** | **Removal trigger:** when the identity ADR is accepted, SEC-1 to SEC-3 are implemented in the same change, ISC-3 and ISC-4 switch to per-user, and the §10 deviation is removed. |

### 4.2 Security requirements

| ID | Requirement |
|---|---|
| **SEC-1** | *(Deferred until identity, ISC-5.)* The endpoint requires an authenticated caller. |
| **SEC-2** | *(Deferred until identity, ISC-5.)* The caller needs an explicit permission (for example the `invoices:export` policy, applied with `RequireAuthorization`). Being able to read invoices isn't enough. |
| **SEC-3** | *(Deferred until identity, ISC-5.)* Rows are limited to invoices the caller may access (tenant or customer scope), applied **in the query**, not filtered afterwards. A `customerId` outside the caller's scope returns an empty file or 404, never another tenant's data. |
| **SEC-4** | Only the BR-4 / BR-4a columns are exported (BR-9). Internal fields are excluded. |
| **SEC-5** | **CSV formula-injection protection.** `CustomerName` and line `Description` are controlled by users. A text cell starting with `=`, `+`, `-`, `@`, tab or carriage return gets a single quote added at the front, so spreadsheet tools don't run it as a formula (OWASP CSV Injection). This applies to every text cell. |
| **SEC-6** | Error responses contain no data from rows or other tenants. Messages are generic, with a stable `code` (fixes review finding S2 for this endpoint). |
| **SEC-7** | **Audit:** every export attempt, successful or rejected, records actor, time, parameters, row count and outcome. The audit log never contains row contents. |
| **SEC-8** | **Rate limiting** per user (for example 5 exports per minute). Until identity exists, ISC-3 applies instead. |
| **SEC-9** | `Cache-Control: no-store`, so files aren't cached by proxies or browsers. The filename is built by the server only, never from user input. |
| **SEC-10** | Logs never contain exported data. Only the parameters and counts are logged. |

## 5. Performance requirements

| ID | Requirement |
|---|---|
| **PERF-1** | **Streaming:** memory use is roughly constant whatever the row count. Rows are read and written in batches; the full result is never held in memory or in a single string. |
| **PERF-2** | **Latency target:** p95 ≤ **2 s to the first byte** and ≤ **5 s total** for a 10,000-row export at either level, measured against the **target relational database**. The InMemory provider can't validate this (EF Core docs: not optimised for performance). |
| **PERF-3** | One count query plus one streaming query (or a fixed number of batch queries). No query per row or per invoice. |
| **PERF-4** | **Required indexes** on the relational database: `(TenantId, CreatedAtUtc, Id)` for filtering and sorting, plus `CustomerId`, `Status`, and the invoice-number unique index from SPEC-003. Recorded with the persistence ADR. |
| **PERF-5** | The 366-day limit (BR-3) and 10,000-row cap (BR-8) keep the worst case bounded. Raising either needs a new spec, likely with asynchronous export. |
| **PERF-6** | Exports don't block other requests. Everything is async from database to response, and rate limiting (ISC-3 / SEC-8) prevents export from starving interactive traffic. |

## 6. Acceptance criteria

**Functional**
1. **Given** invoices inside and outside a date range, **when** I export that range, **then** only invoices with `createdFrom ≤ CreatedAt < createdTo` appear, sorted per BR-6.
2. **Given** `status=Paid&status=Sent`, **then** only invoices with those statuses appear. **Given** `customerId=X`, **then** only X's invoices appear.
3. **Given** an invoice with partial payments, **when** exported at invoice level, **then** its `TotalAmount`, `AmountPaid` and `OutstandingBalance` equal the corresponding `Invoice` properties exactly.
4. **Given** no matching invoices, **then** the response is `200` with only the header row, at either level.
5. **Given** an unsent invoice, **then** `SentAtUtc` and `DueAtUtc` are empty.
6. **Given** more than 10,000 rows for the chosen level (for example 4,000 invoices with 3 lines each at `level=line`), **then** the response is `422` with `export.too_many_rows` and no file body.
7. **Given** a missing date range, a range over 366 days, or `createdFrom ≥ createdTo`, **then** the response is `422` with the matching `code`.
8. **Given** an unknown `format`, `level` or `status`, **then** the response is `422`. **Given** a non-GUID `customerId`, **then** the response is `400`.
9. **Given** no `level` parameter, **then** the export is at invoice level.

**Line level**

10. **Given** an invoice with 3 lines, **when** exported with `level=line`, **then** it produces 3 rows with `LineNumber` 1–3 in the order the lines were added, and each `LineTotal` equals `InvoiceItem.TotalPrice`.
11. Line rows have the BR-4a columns in order and **don't** contain `TotalAmount`, `AmountPaid` or `OutstandingBalance`.
12. An invoice with no lines produces no rows at line level, and one row with `LineCount = 0` at invoice level.

**Currency and invoice number**

13. Every row's `Currency` equals the configured ISO 4217 code. The app refuses to start if the setting is missing or isn't a valid 3-letter code.
14. Every row's `InvoiceNumber` equals the number assigned by SPEC-003. For an unsent invoice it is empty.

**Format**

15. The response has `text/csv; charset=utf-8`, an `attachment` disposition with the server-built filename including the level, and `Cache-Control: no-store`.
16. The file starts with a UTF-8 BOM, uses CRLF, and has the header for the chosen level in order. A customer name or line description containing `,`, `"` or a line break round-trips correctly through an RFC 4180 parser.
17. Amounts, quantities and dates use invariant formatting, whatever the server's culture. A test runs under a culture such as `de-DE` to prove it.

**Security (interim controls)**

18. **Given** the feature flag is off (the default), **then** `GET /invoices/export` returns `404`. **Given** it's on, **then** the endpoint works.
19. A customer name or line description of `=HYPERLINK("http://x")` (and values starting with `+`, `-`, `@`, tab or CR) is exported with a leading `'`.
20. Every attempt produces exactly one audit entry with actor (`"anonymous"`), client IP, parameters, row count and outcome, and no row data.
21. Going over the per-IP rate limit returns `429`.
22. *(Once identity exists, ISC-5)* an anonymous request gets `401`, a user without `invoices:export` gets `403`, and a user can't export another tenant's invoices even by passing their `customerId`.

**Architecture and quality**

23. **Code placement:**
    - No CSV or formatting code in Api or Domain.
    - No `IQueryable` or EF types outside Infrastructure.
    - The handler is `internal`, and contracts use primitives or DTOs.
    - `Invoicing.ArchitectureTests` stays green.
24. **Tests at the right layers:**
    - Application tests (fakes) cover parameter validation, BR-8 at both levels, and the call to the formatter.
    - Integration tests cover criteria 1–21.
    - CSV formatter tests cover escaping and injection. Placing them in a new `Invoicing.Infrastructure.Tests` project means updating ADR-002.
25. **Paperwork:**
    - ADR-004 is accepted.
    - `architecture.md` is updated, including the §10 deviation for shipping without authentication (GOV-4, GOV-5).
    - All existing tests stay green.
26. *(Before production)* PERF-2 is shown against the relational database with 10,000 rows at each level.

## 7. Resolved decisions (2026-12-06)

| # | Question | Decision | Where it's reflected |
|---|---|---|---|
| 1 | Include currency? | **Yes, add a `Currency` column.** In v1 it holds one system-wide configured ISO 4217 code, because the Domain has no currency yet. | BR-4, BR-4a, BR-11, §3.2, criterion 13, ADR-004 |
| 2 | Is a readable invoice number a prerequisite? | **Yes.** A separate spec, SPEC-003 Invoice Number, must be delivered before or with this one. | Header, BR-4, BR-4a, BR-12, PERF-4, criterion 14 |
| 3 | Line-level export in v1? | **Yes.** `level=line` gives one row per invoice line, alongside the default invoice level. | §1, BR-2, BR-4a, BR-6, BR-8, criteria 6 and 9–12 |
| 4 | Ship before authentication? | **Yes, ship before authentication**, with interim controls (feature flag off by default, trusted networks only, per-IP rate limiting and audit). SEC-1 to SEC-3 are deferred until identity exists. Risk accepted in ADR-004. | §4.1, §4.2, §3.5, criteria 18–22, ADR-004 |
| 5 | Are the limits right? | **Confirmed:** maximum 10,000 rows and a 366-day range. | BR-3, BR-8 |
