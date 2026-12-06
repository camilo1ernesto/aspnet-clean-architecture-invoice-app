# PL-001: Implementation plan for SPEC-002 Invoice Export

> **Status:** Approved and implemented (2026-12-06). See §5 for differences from the plan.
> **Date:** 2026-12-06
> **Implements:** [SPEC-002 Invoice Export](../specifications/SPEC-002-invoice-export.md)
> **Decisions:** [ADR-004](../architecture/adr/ADR-004-invoice-export.md) (Accepted), ADR-001, ADR-002, ADR-003
> **Prerequisite:** [SPEC-003 Invoice Number](../specifications/SPEC-003-invoice-number.md), implemented in PR #4 and not yet merged

## 1. Decisions taken before planning

| # | Topic | Decision | Reason |
|---|---|---|---|
| 1 | Line order (BR-4a) | Add `InvoiceItem.Position`, set by `Invoice.CreateNew`. **No backfill at startup.** | EF Core doesn't guarantee child order. The InMemory database is recreated on every start and the seed data has no invoices, so a backfill would never run. The gap is recorded for the persistence ADR. |
| 2 | Audit (SEC-7, ISC-4) | One structured log entry per export attempt. | There is no audit store. This matches the SPEC-003 send audit. It is recorded as an interim measure in `architecture.md` §10. |
| 3 | CSV formatter tests | New `Invoicing.Infrastructure.Tests` project, plus an ADR-002 amendment. | Escaping and formula-injection rules deserve focused unit tests. |
| 4 | Branch | `feature/spec-002-invoice-export`, built on `feature/spec-003-invoice-number`. | SPEC-003 isn't merged yet. The PR targets PR #4's branch until #3 and #4 are merged. |

## 2. Steps

### Step 0: Prerequisites and documentation status
- Confirm all tests pass on the new branch.
- Mark SPEC-002 as implemented, and fix its §3.7, which still calls ADR-004 "Proposed".

### Step 1: Domain, line position (BR-4a, criterion 10)
- `InvoiceItem.Position` (`int`, read-only). `Invoice.CreateNew` sets it to 1..n in the order the lines are given.
- Domain tests:
  - positions are 1..n in input order;
  - a single line gets 1;
  - an invoice with no lines has no positions.

### Step 2: Application, export contracts
- Slice `Invoices/ExportInvoices/`:
  - `ExportInvoicesQuery` takes only primitives: `level`, `format`, `status[]`, `customerId?`, `createdFrom?`, `createdTo?`. Text values are parsed in the handler, so an unknown value returns 422, not 400.
  - Row types `InvoiceExportRow` and `InvoiceLineExportRow`. Money values are copied from the Domain's calculated properties (BR-5).
  - `ExportLevel` and `ExportCriteria`, which hold the validated filters.
- Ports:
  - `IInvoiceExportReader`: `CountAsync(criteria, level, ct)`, and `ReadInvoiceRowsAsync` / `ReadLineRowsAsync(criteria, ct)`, both returning `IAsyncEnumerable` (APP-7, PER-4).
  - `IInvoiceExportFormatter`: `ContentType`, `FileExtension`, and `WriteAsync(level, rows, stream, ct)`.
- `ExportOptions`:
  - `Currency`: one ISO 4217 code, validated at startup as exactly 3 letters A–Z (BR-11). If it is missing or invalid, the app doesn't start.
  - `InvoiceExportEnabled`: the feature flag, default `false`.
  - Both are bound in `Program.cs`, the same way as `NumberingOptions`.
- New `ExportErrors` codes: `export.invalid_date_range`, `export.range_too_large`, `export.invalid_filter`, `export.unsupported_format`, `export.too_many_rows`.

### Step 3: Application, handler (validate before streaming)
- Validation:
  - the date range is required, `from` must be before `to`, and the range is at most 366 days (BR-3);
  - `level` must be `invoice` (the default) or `line`, every `status` must be a real status, and `format` must be `csv`;
  - the rows for the chosen level are counted, and more than 10,000 is rejected (BR-8).
- Failures throw `BusinessRuleViolationException`, which returns 422 under ADR-003. These are input rules for the use case; no Domain rule is involved.
- The handler returns `InvoiceExportResult`, which holds:
  - the file name built by the server (`invoices-<level>-<from>-<to>.csv`);
  - the content type and the row count;
  - a `WriteToAsync(Stream, ct)` function. The rows are read only when the Api calls it.

  All checks happen before the response starts, so a client never gets a half-written `200`.
- Application tests with fakes (about 15):
  - each validation rule;
  - BR-8 at both levels, including the boundary at exactly 10,000;
  - the default level;
  - the formatter receives the right level and rows.

### Step 4: Infrastructure, reader
- `InvoiceExportReader` uses EF Core with no tracking:
  - filters: date range, statuses, customer;
  - order: `CreatedAt`, then `Id` (BR-6);
  - batches of 500 invoices, loading `Customer` and `Items` per batch only, with lines in `Position` order.
- Rows are built from the Domain's calculated properties:
  - `SentAt` and `DueAt` are empty when `SentAt` is `null` (BR-10);
  - the customer email is never read (BR-9).
- At line level, the count counts lines, not invoices.
- EF configuration for `Position`.

### Step 5: Infrastructure, CSV formatter
`CsvInvoiceExportFormatter` is hand-written, with no new package (ADR-004):
- UTF-8 with BOM, CRLF line endings, and the header for each level in the order the spec gives;
- RFC 4180 quoting: values with commas, quotes or line breaks are wrapped in quotes, with inner quotes doubled;
- invariant culture: amounts exactly as stored, dates as `yyyy-MM-ddTHH:mm:ssZ`;
- a leading `'` on text cells that start with `=`, `+`, `-`, `@`, tab or CR (SEC-5, formula-injection protection);
- asynchronous writes through a `StreamWriter`, flushed per batch (PERF-1).

### Step 6: New test project `Invoicing.Infrastructure.Tests`
- References Infrastructure. Internals are made visible to it with `InternalsVisibleTo`.
- Uses the same xUnit packages and versions as the existing test projects, so no new third-party packages.
- Formatter tests (about 15):
  - escaping, the injection prefixes, BOM and CRLF;
  - header order at both levels;
  - empty cells, and invariant output under `de-DE`;
  - a parse-back check.
- ADR-002 amendment: adds this project for Infrastructure adapters that have no HTTP surface.

### Step 7: Api, endpoint and interim controls
- `GET /invoices/export` is mapped **only when** `Features:InvoiceExport=true`. Otherwise the route returns 404 (ISC-1).
- The endpoint:
  - binds the query, including `customerId` as `Guid?`, so a malformed value gets the framework's 400;
  - calls `mediator.Send`;
  - sets the content type, `Content-Disposition` and `Cache-Control: no-store`;
  - writes the file through `WriteToAsync`.
- Rate limiting (ISC-3): the built-in ASP.NET Core 8 rate limiter, fixed window, 5 requests per minute per client IP, returning 429. The limit is configurable.
- Audit (SEC-7, ISC-4, SEC-10): one structured log entry per attempt, written by the endpoint:
  - actor `"anonymous"`, client IP, parameters, row count, and outcome (success, a 422 code, or rate-limited);
  - no row data;
  - the rate limiter's rejection callback logs the rate-limited attempts.

  This is logging, not business logic, and follows the SPEC-003 send audit.
- `appsettings.json`: add `Export:Currency` (`EUR`), `Features:InvoiceExport: false`, and the rate-limit settings.

### Step 8: Integration tests (`InvoiceExportEndpointTests`, about 25)
The tests use a factory with the feature flag on. They cover SPEC-002 criteria 1–21:
- filters and sort order;
- Domain amounts after partial payments;
- an empty result returns only the header row;
- unsent invoices have empty date cells and an empty number;
- more than 10,000 lines (for example 3,334 invoices with 3 lines each) returns 422;
- each validation code, and a malformed `customerId` returns 400;
- line numbers and the line-level columns;
- an invoice with no lines;
- the currency column;
- response headers, the BOM, and a round-trip of a value containing a comma, a quote and a line break;
- output under the `de-DE` culture;
- flag off returns 404;
- the formula-injection prefix;
- exactly one audit entry per attempt, captured with a test logger provider;
- 429 after the rate limit is exceeded;
- an invalid currency stops startup.

The rate-limit test gets its own factory with a low limit.

### Step 9: Architecture tests
- Add `IInvoiceExportReader` to the persistence ports the Api must not use.
- Add a test that the export handler is `internal`.
- The existing guards already keep CSV code out of Api (no `Infrastructure` references outside `Program.cs`) and out of Domain.

### Step 10: Documentation (GOV-4, GOV-5)
- `architecture.md`:
  - add `IInvoiceExportReader` and `IInvoiceExportFormatter` to the Application ports (§3.2 and §6);
  - state that the export reader is a read-side port, separate from `IInvoiceRepository`;
  - add `InvoiceItem.Position` to the Domain concepts (§3.1).
- `architecture.md` §10, new rows:
  - "Invoice export ships without authentication (interim controls per ADR-004)";
  - "The audit trail is application logs, not a durable audit store";
  - "Line `Position` is unset for lines saved before this change; a relational provider needs a backfill";
  - "PERF-2 has not been proven (InMemory)".
- A deployment note for ISC-2: enable the feature flag only where the API is reachable from trusted networks.

### Step 11: Build, test and review
- Run the full build and all tests.
- Run the architecture, security and test review agents. Address their findings and report back before committing.

## 3. Risks and notes

- **Test speed.** The BR-8 integration test seeds about 3,300 invoices into the shared InMemory store, which adds a few seconds. The test is still required.
- **Rate-limit partitioning.** The limiter partitions by client IP. The test server's IP may be empty, so requests without an IP share one partition. A separate factory keeps this from affecting other tests.
- **Shared database.** Export tests read the database that other test classes write to. They use a dedicated customer and date range rather than counting all invoices.
- **Dependencies.** No new third-party packages. Rate limiting and logging are part of ASP.NET Core 8. The new test project uses only packages the existing test projects already use.
- **Performance.** PERF-2 (latency for 10,000 rows) can't be proven on InMemory. This is accepted in ADR-004 and must be shown against the relational database before production.

## 4. Estimated size

About 20 new production files and about 55 new tests, delivered in a single PR.

## 5. Differences from the plan

Recorded during implementation:

- **Feature flag location.** The flag is read directly from `Features:InvoiceExport` when endpoints are mapped, not stored in `ExportOptions`. `ExportOptions` holds only `Currency` and `RateLimitPerMinute`.
- **Formatter port.** `IInvoiceExportFormatter` has one write method per level (`WriteInvoiceRowsAsync`, `WriteLineRowsAsync`) instead of a single `WriteAsync(level, ...)`. This keeps each level's rows strongly typed. It also exposes `Format`, so the handler checks the `format` parameter against the formatter itself.
- **Dates as text.** `createdFrom` and `createdTo` reach the handler as text and are parsed as UTC there. A malformed date returns 422 `export.invalid_date_range`, not the framework's 400, and the time zone handling doesn't depend on the binder.
- **Audit placement.** The audit entry is written by an endpoint filter that only observes the outcome and rethrows errors unchanged for the ADR-003 handler. Requests rejected during binding (400) are not audited, because they never reach the endpoint.
- **Error handling fix.** `BadHttpRequestException` is now mapped to its own status code (ADR-003 Amendment 2). In Development, binding failures were returning 500 instead of 400. This also affects the existing endpoints.
- **Deployment note.** The ISC-2 note is in `docs/deployment-notes.md`.
- **Options binding.** `ExportOptions` is bound in `Program.cs`, not by Infrastructure as ADR-004 decision 5 first said. ADR-004 Amendment 1 and SPEC-002 §3.1 now record this.

### Changes after the reviews

- **Audit timing.** The audit entry for a successful export is written after streaming, with the rows actually written. Failures and aborts during streaming get their own outcomes. Formatters return the number of rows written.
- **Generic error messages.** Export errors no longer echo input or the matching row count. Binding failures return a fixed detail (ADR-003 Amendment 3).
- **More tests:** the tie-break and batch boundaries, no file body on a 422, both audit failure paths, a missing currency key, CRLF, and the shape of the 400 response. The architecture guardrails also cover `TextWriter`, the Api and `IQueryable`.
- **Deferred items** are recorded in `architecture.md` §10: proxy and IPv6 handling for the rate limit, wider formula-injection triggers, `AllowedHosts`, the difference between the count and the rows written, and status names in the file format.
