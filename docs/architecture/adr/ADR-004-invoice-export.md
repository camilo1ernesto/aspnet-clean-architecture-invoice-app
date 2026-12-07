# ADR-004: Invoice Export

## Status

Accepted — 2026-12-06

## Context

SPEC-002 (Invoice Export) adds the first feature that sends bulk financial data out of the system: a CSV download of filtered invoices, at invoice level or invoice-line level, capped at 10,000 rows and a 366-day range.

`architecture.md` §9 (GOV-1) requires an ADR because the feature makes decisions about:
- **integration:** a file format that external tools consume;
- **persistence:** a new read path and port;
- **security:** shipping without authentication;
- **cross-cutting configuration:** the currency setting.

Forces:
- **Layering (ADR-001):** formatting and querying must not leak into Domain or Api, and ORM types must not leave Infrastructure (PER-4).
- **Correctness (SPEC-002 BR-5):** exported amounts must equal what the Domain calculates. The Domain is the only owner of that formula (AP-5).
- **Memory and latency (SPEC-002 PERF-1, PERF-2):** up to 10,000 rows must stream with roughly constant memory.
- **Missing capabilities:**
  - the Domain has no currency (`architecture.md` §9 item 8);
  - there is no readable invoice number (to be delivered by SPEC-003);
  - there is no authentication (`docs/architecture-review.md`, S1).
- **Business decision (2026-12-06):** the business decided to ship the export **before** authentication exists.

## Decision

1. **Format: CSV only in v1.**
   - RFC 4180: UTF-8 with BOM, CRLF line endings, invariant culture, ISO-8601 UTC dates.
   - Written by a **hand-written formatter**. No third-party CSV package is added.
   - Formula-injection protection is part of the formatter: text cells starting with `=`, `+`, `-`, `@`, tab or CR get a leading `'`.
2. **Ports and placement.**
   - **Application** owns:
     - the `ExportInvoicesQuery` slice;
     - the row DTOs;
     - the parameter validation, including the 10,000-row cap;
     - two ports: `IInvoiceExportReader` (returns `IAsyncEnumerable` rows plus a count) and `IInvoiceExportFormatter` (writes rows to a `Stream`).
   - **Infrastructure** implements both ports.
   - **Api** only binds parameters, applies the interim controls (decision 6), sends the query and streams the result.

   A new format (for example XLSX) is a new formatter adapter, with no change to Application or Api.
3. **Read path: materialise in batches, use the Domain's calculations (SPEC-002 §3.3, option a).**
   - The reader loads invoices with their items in **batches**, with no tracking, ordered by `(CreatedAtUtc, Id)`.
   - It maps each invoice using the `Invoice` / `InvoiceItem` calculated properties (`TotalAmount`, `AmountPaid`, `OutstandingBalance`, `TotalPrice`).

   Projecting the amounts in the query (option b) is **rejected for v1**, because it would duplicate the Domain's money formula in LINQ. It can be revisited only with a test proving the results equal the Domain values.
4. **Validate before streaming.**
   - Parameters are validated and the row count is checked (at the requested level) **before** the response starts.
   - Failures use the ADR-003 convention, so a client never receives a half-written `200`.
   - Cancellation stops the query and the write.
5. **Currency: one configured system-wide value.**
   - An Application-owned options type holds a single ISO 4217 code, bound from configuration in the composition root (`Program.cs`, like the numbering prefixes; see Amendment 1) and **validated at startup**. The app fails to start if it's missing or invalid.
   - Every exported row carries it.
   - This is a **temporary** source. When a Money ADR adds currency to the invoice, the export takes the value from the invoice. The file layout doesn't change, and this decision is superseded for that point.
6. **Security: ship before authentication, with interim controls (risk accepted).**
   - The endpoint is mapped only when the `Features:InvoiceExport` flag is `true`. The flag **defaults to `false`** in every environment.
   - The flag may be enabled only where the API is reachable from trusted networks.
   - Rate limiting and auditing are **per client IP**, with the actor recorded as `"anonymous"`.
   - Authentication, the `invoices:export` permission and tenant scoping in the query (SPEC-002 SEC-1 to SEC-3) are **deferred**. They are added **in the same change** that introduces identity, with no new decision needed.
   - Until then, the endpoint is recorded as a deviation in `architecture.md` §10, referencing this ADR (GOV-5).
7. **Invoice number dependency.** The export uses the readable number from SPEC-003. This ADR doesn't decide how numbers are generated; SPEC-003 and its own ADR do.

### Rules in `architecture.md` this ADR adds or changes

Applied in the change that implements SPEC-002 (GOV-4):
- §3.2 and §6 (PER-1): add `IInvoiceExportReader` and `IInvoiceExportFormatter` to the Application-owned ports.
- §6: the export reader is a read-side port, separate from `IInvoiceRepository`. PER-2 (repositories per aggregate root) still applies to writes.
- §10: add the deviation "Invoice export ships without authentication (interim controls per ADR-004)".

No existing rule is relaxed.

### Amendment 1 (2026-12-06, SPEC-002 implementation)

- **Where options are bound (decision 5).** The currency and the rate limit are bound and validated in the composition root (`Program.cs`), following the precedent of `NumberingOptions` (ADR-005). The options type stays Application-owned; API-5 allows composition in `Program.cs`. Infrastructure doesn't read configuration for the export.
- **Audit timing (decision 6).** A successful export is audited only after the body has been streamed, with the number of rows actually written. A failure or client abort during streaming is audited as `error` or `aborted`. The logged parameters are truncated to 512 characters.
- **Deferred interim-control hardening.** Forwarded-headers support with trusted proxies, IPv6 prefix partitioning for the rate limit, and the audit log format and retention are open. They are recorded in `architecture.md` §10 and `docs/deployment-notes.md`, and must be decided before the flag is enabled behind a proxy.

## Consequences

### Positive

- The Domain stays the only owner of money calculations. Export can't drift from what the API reports.
- Formatting and querying live in Infrastructure behind ports, so formats and the persistence provider can change without touching Application (AP-3, PER-6).
- Streaming with batching and the 10,000-row cap bound memory and latency.
- Formula-injection protection is built into the only CSV writer, so it can't be forgotten in one place.
- No new third-party dependencies.

### Negative / Trade-offs

- **Security risk accepted.** Until identity exists, anyone who can reach an environment where the flag is on can export **all** invoices, at either level, for any customer. The mitigations (default-off flag, trusted networks only, per-IP rate limiting, audit) reduce but **do not remove** this risk. They depend on correct deployment configuration, which no automated test can prove. The risk is owned by the business decision of 2026-12-06 and must be revisited when the identity ADR is written.
- Materialising batches of aggregates costs more than a pure projection. That's acceptable at 10,000 rows, but PERF-2 must be proven against the target relational database. The InMemory provider can't prove it.
- **A single configured currency is wrong** for any tenant or invoice in another currency. Multi-currency is out of scope until the Money ADR.
- **SPEC-002 can't be completed before SPEC-003** (invoice number).
- **Line numbering may need a Domain change.** BR-4a needs a stable order of lines within an invoice. If the current model can't guarantee one, an explicit position on `InvoiceItem` must be added (a Domain change with tests).
- **A new test project may be needed.** Placing the CSV formatter's unit tests in a new `Invoicing.Infrastructure.Tests` project requires an update to ADR-002.
