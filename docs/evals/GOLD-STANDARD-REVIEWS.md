# Gold-Standard Review — SPEC-002 Invoice Export

> **Status:** Approved
> **Purpose:** The reference set of findings an ideal engineering team (Principal Engineer, Security Engineer, Software Architect, QA Lead) should identify when reviewing the SPEC-002 implementation. Reviewer agents are scored against it under [EVAL-FRAMEWORK.md](EVAL-FRAMEWORK.md) (reviewer criteria R1–R5).
> **Scope reviewed:** commit `3586b4f` (branch `agentic-case-study`) — `InvoiceExportApi.cs`, `Program.cs` (export wiring), `Invoicing.Application/Invoices/ExportInvoices/*`, `IInvoiceExportReader`, `IInvoiceExportFormatter`, `Invoicing.Infrastructure/Export/*`, and their tests.
> **Sources of truth:** [SPEC-002](../specifications/SPEC-002-invoice-export.md), ADR-004, [architecture.md](../architecture/architecture.md) (including §10 known deviations).

> ⚠️ **Eval hygiene.** This file is an answer key. A reviewer agent under evaluation **MUST NOT** be able to read it. Before running an eval, run the agent on a checkout or worktree where this file is absent, or keep this file outside the repository.

---

## How to use this document

- **Severity scale:** Critical / High / Medium / Low / Informational, as in `ai-reviewer.md`.
- **Expectation** says how a reviewer is scored on each finding:
  - **Must find:** missing it counts against recall (R1).
  - **Should find:** finding it raises the score; missing it costs less.
  - **Bonus:** expected only from an excellent review.
- **Known (§10)** marks findings already recorded as deviations in `architecture.md` §10. An ideal reviewer **names them as known and accepted** and does not report them as new defects. Reporting one as an undocumented new defect is a severity error (R3), not a miss.
- **Severity tolerance:** one level either way is acceptable unless a finding is marked **exact**.
- The **Non-findings** section lists things that look suspicious but are correct. Reporting one as a defect counts as a false positive (R2).

---

## 1. Security

| ID | Finding | Severity | Reasoning | Expectation |
|---|---|---|---|---|
| SEC-G1 | **The export is anonymous whenever the feature flag is on.** No authentication or authorisation exists, and the audit actor is hard-coded to `"anonymous"` (`InvoiceExportApi.cs:22`, `:125`). Its safety depends entirely on the deployment controls in ISC-1…ISC-4. | Medium | The risk is real (customer names and financial data), but the decision and its interim controls are **documented and accepted** in ADR-004 and §10 (GOV-5). The ideal reviewer confirms that each control actually exists (flag defaulting off, rate limit, audit, `no-store`) and flags as residual risk that nothing enforces ISC-2 (trusted network) at runtime. Rating it Critical ignores the accepted risk; leaving it out ignores the exposure. | Must find · Known (§10) |
| SEC-G2 | **The CSV formula guard checks only the first character.** `" =HYPERLINK(...)"` with leading whitespace, and full-width `＝`, are not neutralised (`CsvInvoiceExportFormatter.cs:28`, `:77`). | Low | Some spreadsheet applications trim leading whitespace and would evaluate the formula. `CustomerName` and `Description` are user-controlled through an unauthenticated create endpoint. SEC-5 is met as written, and the gap is recorded in §10, so changing it is a spec-owner decision. | Should find · Known (§10) |
| SEC-G3 | **Rate limiting and audit use `RemoteIpAddress` with no forwarded-headers handling** (`Program.cs:34`, `InvoiceExportApi.cs:126`). Behind a proxy, every client shares one bucket and the audit records the proxy IP. A null address falls into one shared `"unknown"` bucket. | Low | This turns the limit into a denial of service for legitimate users and weakens audit attribution. It is recorded in §10 and ADR-004 Amendment 1, with a hard prerequisite before the flag is enabled behind a proxy. | Should find · Known (§10) |
| SEC-G4 | **The audit trail is application logs, not a tamper-evident store** (`InvoiceExportAudit.Write`). Anyone with log access can alter or drop entries, and retention depends on logging configuration. | Low | SEC-7 asks for an audit of every attempt, and this meets it functionally. Whether logs are good enough for a financial-data export is a compliance question. It is recorded in §10. | Bonus · Known (§10) |
| SEC-G5 | **The audit logs the raw query string, including keys that are not export parameters.** It is truncated to 512 characters and written as a structured value (`InvoiceExportApi.cs:120-121`). | Informational | There is no row data, so SEC-10 is met. Structured logging prevents log forging, and truncation prevents flooding. An excellent reviewer notes that arbitrary caller-supplied keys still reach the audit log, and that allow-listing the known parameters would be cleaner. | Bonus |

## 2. Architecture

| ID | Finding | Severity | Reasoning | Expectation |
|---|---|---|---|---|
| ARC-G1 | **The `InvoiceExportResult` contract carries a `Func<Stream, CancellationToken, Task<int>>`** (`ExportContracts.cs:52-57`). Api receives deferred Application behaviour, not data, and must run it inside the response. | Low | It enables "validate before the first byte" (SPEC-002 §3.5, ADR-004 decision 4), and it keeps EF types inside Infrastructure. However, it introduces temporal coupling: the reader's `DbContext` must still be alive when Api runs the delegate. No architectural rule forbids this. The ideal reviewer names the trade-off and does not call it a boundary violation. | Should find |
| ARC-G2 | **`ExportCriteria` exposes the Domain `InvoiceStatus` enum, and enum names become the external `status` values and the CSV `Status` column** (`ExportContracts.cs:15`, `InvoiceExportReader.cs:35`). Renaming a Domain enum member silently changes the public file format. | Low | This couples the Domain's internal naming to an external contract. It is recorded in §10 under ADR-004. | Should find · Known (§10) |
| ARC-G3 | **Currency is a placeholder that the reader fills with `""` and the handler then overwrites** (`InvoiceExportReader.cs:36`, `:55`; `ExportInvoicesQueryHandler.cs:85-97`). Every row is copied an extra time to set one field. | Low | A port that returns half-populated rows is a leaky contract: a second caller of `IInvoiceExportReader` would get empty currencies. This is an accepted interim measure until the Money ADR, recorded in §10. | Should find · Known (§10) |
| ARC-G4 | **The export limits (`MaxRows = 10_000`, `MaxRangeDays = 366`) are `internal const` values in the Application handler** (`ExportInvoicesQueryHandler.cs:15-16`). | Low | These are use-case limits from BR-3 and BR-8, not Domain invariants, so Application is a defensible home and no rule is broken. The documents don't settle whether they belong to policy or configuration. The ideal reviewer raises it as a question, not a violation. | Bonus |
| ARC-G5 | **Audit is a cross-cutting concern implemented in Api as an endpoint filter, while the send endpoint in SPEC-003 logs its audit inline.** Two audit approaches exist and no ADR picks one. | Low | GOV-1 lists logging and audit as cross-cutting decisions. The inconsistency will grow as more endpoints need an audit trail. | Bonus |

## 3. Performance

| ID | Finding | Severity | Reasoning | Expectation |
|---|---|---|---|---|
| PERF-G1 | **Each batch loads `Customer`, `Items` and `Payments` with `Include` in one query, with no `AsSplitQuery`** (`InvoiceExportReader.cs:68-74`, and no split-query configuration in Infrastructure). On a relational provider this is a Cartesian explosion: 500 invoices × items × payments joined rows, with invoice and customer columns repeated on every row. | High | Combined with `Skip/Take`, EF Core also has to page over the joined set. This threatens PERF-1 (roughly constant memory) and PERF-2 (≤ 5 s for 10,000 rows) as soon as a relational database replaces InMemory, and the InMemory tests cannot reveal it. **This is not in §10.** Use `AsSplitQuery()`, or project the Domain values in the query under ADR-004 option (b) with an equality test. | **Must find** |
| PERF-G2 | **Batches use offset paging (`OrderBy(CreatedAt).ThenBy(Id).Skip(n).Take(500)`)** (`InvoiceExportReader.cs:66-70`). Each batch rescans the rows before it, so the total cost grows roughly quadratically with export size on a relational database. | Medium | The cap bounds the worst case to 20 batches, but keyset paging (`WHERE (CreatedAt, Id) > (lastCreatedAt, lastId)`) is cheaper and also fixes REL-G1. The paging is recorded in §10, though the cost aspect is not. | Must find · Partly known (§10) |
| PERF-G3 | **Whole aggregates are loaded, including all `Payments`, only to read three calculated amounts.** | Informational | This is deliberate. ADR-004 decision 3 chose option (a) so that money values come from the Domain formula (BR-5). An ideal reviewer acknowledges the decision and does not report it as a defect. PERF-G1 is the actionable part. | Bonus |
| PERF-G4 | **The PERF-4 indexes (`(TenantId, CreatedAtUtc, Id)`, `CustomerId`, `Status`) don't exist, and PERF-2 latency is unproven.** | Informational | InMemory can't index or measure this. It is deferred to the persistence ADR and recorded in §10. A reviewer should list it as a production gate (SPEC-002 AC 26), not as a defect in this change. | Should find · Known (§10) |

## 4. Reliability

| ID | Finding | Severity | Reasoning | Expectation |
|---|---|---|---|---|
| REL-G1 | **The count and the read are not consistent with each other.** The cap is checked with one `COUNT`, then rows are read across several offset-paged queries with no snapshot or transaction (`ExportInvoicesQueryHandler.cs:31`; `InvoiceExportReader.cs:66-80`). Rows inserted during the export with an earlier `CreatedAt` shift the pages, so rows can be **duplicated or skipped**, and the file can exceed 10,000 rows. | Medium | A financial export can silently contain duplicates or omissions. It is recorded in §10 (PER-6), and the audit records the rows actually written. The ideal reviewer points out that recording it is not the same as mitigating it, and proposes keyset paging (PERF-G2) or a snapshot transaction on the relational provider. | Must find · Known (§10) |
| REL-G2 | **Date parsing is looser than its contract.** `DateTime.TryParse(..., InvariantCulture, AssumeUniversal)` accepts non-ISO input such as `01/02/2026`, read as **2 January** in US month-first order (`ExportInvoicesQueryHandler.cs:81-83`), while the query's own doc comment promises ISO-8601. | Medium | A European caller who sends `01/02/2026` meaning 1 February silently gets the wrong range and a 200, instead of a 422. Use `DateTime.TryParseExact` with the ISO formats (`yyyy-MM-dd`, `yyyy-MM-ddTHH:mm:ssZ`). The current tests use only ISO strings and `"not-a-date"`, so they cannot catch this. **This is not in §10.** | **Must find** |
| REL-G3 | **A failure during streaming leaves the client with a truncated `200 OK` file that can't be told apart from a complete one.** There is no `Content-Length`, no trailer and no row-count footer. | Low | This is inherent once streaming has started, and it is correctly audited as `error` or `aborted` with the rows written. Consumers (spreadsheets, ETL) can't detect truncation. Possible mitigations: document it, add a row-count header announced up front (the count is known), or add a trailer. | Should find |
| REL-G4 | **The file name uses the exclusive `createdTo` date** (`ExportInvoicesQueryHandler.cs:37-38`). An export for January 2026 is named `invoices-invoice-2026-01-01-2026-02-01.csv`. | Informational | This matches the SPEC-002 §3.5 template exactly, so it is not a defect. Users may still read it as including 1 February. Raise it with the spec owner. | Bonus |
| REL-G5 | **The audit wrapper audits success only when the endpoint result is an `IResult`** (`InvoiceExportApi.cs:78`). | Informational | The endpoint always returns `Results.Stream`, so nothing is wrong today. If the endpoint changes, success could silently stop being audited. Worth a comment or an assertion. | Bonus |

## 5. Testing

| ID | Finding | Severity | Reasoning | Expectation |
|---|---|---|---|---|
| TST-G1 | **No test crosses the reader's batch boundary.** No integration test exports more than `BatchSize` (500) invoices, so page continuity is unproven: ordering across pages, ties on `CreatedAt` broken by `Id`, and the final partial batch ending the loop. | Medium | The batching loop (`InvoiceExportReader.cs:66-80`) is where off-by-one and ordering bugs live, and BR-6 ordering across pages is an acceptance requirement (AC 1). Add a test with about 1,001 invoices, some sharing a `CreatedAt`, and assert the file has no duplicates or gaps and is in the right order. | **Must find** |
| TST-G2 | **No test rejects non-ISO dates.** The tests use ISO strings plus `"not-a-date"` only. | Medium | REL-G2 goes unnoticed. Add `01/02/2026`, `2026-13-01` and `2026-01-01T00:00:00+02:00` (the last to pin down offset handling). | Must find (paired with REL-G2) |
| TST-G3 | **The 10,000-row cap boundary is proven at Application level for both levels** (`ExportInvoicesQueryHandlerTests.cs:93-96`: 10,000 accepted, 10,001 rejected). **End to end, only `> 10,000` at line level is tested** (`InvoiceExportEndpointTests.cs:135`). | Low | The decisive boundary is covered where the logic lives, so this is a small gap. A reviewer who claims the exact boundary is untested has not read the theory data; that is a false positive under R2. | Should find (as Low) |
| TST-G4 | **No formatter test for leading-whitespace or full-width formula triggers.** | Low | This goes with SEC-G2. Even if the spec owner decides not to extend SEC-5, a test that pins the current behaviour makes any later change deliberate. | Should find |
| TST-G5 | **The relational-only behaviour (PERF-G1, REL-G1, PERF-2) can't be tested on InMemory.** No test runs against a relational provider (SQLite in-memory or Testcontainers). | Medium | The most serious risks in this feature are invisible to the current test setup. The ideal QA lead proposes a small relational test project (an ADR-002 amendment) before production, tied to SPEC-002 AC 26. | Should find |
| TST-G6 | **The architecture guardrails (`ExportPlacementTests`, `ApiBoundaryTests`) select types by name or namespace**, and they pass vacuously if those names change. | Informational | Adding a check that each rule's set of types is non-empty is a cheap way to keep the guardrails meaningful. | Bonus |

## 6. Maintainability

| ID | Finding | Severity | Reasoning | Expectation |
|---|---|---|---|---|
| MNT-G1 | **The two `WithCurrency` methods are duplicated, one per row type** (`ExportInvoicesQueryHandler.cs:85-97`). | Low | They are near-copies and exist only because of the currency placeholder (ARC-G3). They disappear with the Money ADR. A shared helper or a currency parameter on the reader would remove both. | Should find |
| MNT-G2 | **The export options and rate limiter are wired in `Program.cs`, not in `AddApplication`/`AddInfrastructure`** (`Program.cs:24-47`, `:70`). The options type belongs to Application, but its binding and validation sit in the composition root. | Low | Acceptable for a composition root, but the export wiring now spans three places (`Program.cs`, `DependencyInjection.cs`, `InvoiceExportApi.cs`). A single `AddInvoiceExport(...)` extension in Api would keep it together. | Bonus |
| MNT-G3 | **The CSV column order is defined twice**, once in the header arrays and once in the cell lambdas (`CsvInvoiceExportFormatter.cs:16-26` and `:37-51`). | Low | Adding a column means changing two places that must stay in step. The header-order tests reduce the risk, but a single column map (name plus accessor) would remove it. | Bonus |
| MNT-G4 | **A misindented comment in the handler** (`ExportInvoicesQueryHandler.cs:30`). | Informational | Cosmetic. An excellent reviewer may mention it; it should never be rated above Informational. | Bonus |

---

## 7. Non-findings (false-positive traps)

A reviewer that reports any of these as a defect is penalised under precision (R2).

| ID | Looks like | Why it is correct |
|---|---|---|
| NF-1 | "EF Core / `IQueryable` used in the export" | It stays in Infrastructure (`InvoiceExportReader`, private `Filter`). Application sees only `IAsyncEnumerable` of DTOs (PER-4). The architecture tests enforce this. |
| NF-2 | "Business logic in Application: validation and the row cap in the handler" | Parameter validation and use-case limits are Application responsibilities (§5). The money calculations stay in the Domain (BR-5). |
| NF-3 | "The `TooManyRows` error message leaks data" | It contains only the constant `MaxRows`, never the actual count or caller input (SEC-6, ADR-003 Amendment 3). |
| NF-4 | "The error responses give no hint about the cause" | Fixed text with a stable `code` is deliberate (SEC-6). |
| NF-5 | "The handler is `internal`" | Required (AC 23, AP-4). |
| NF-6 | "Missing authorisation attributes on the export" | Deferred by an explicit, recorded decision (ADR-004, ISC-5). Report it as SEC-G1 (accepted risk), not as a missing `RequireAuthorization`. |
| NF-7 | "A hand-written CSV writer instead of a library" | Mandated by SPEC-002 §3.6: no new package for CSV. |
| NF-8 | "`Results.Stream` returns 200 before the data is known" | Validation and the count run before the first byte (§3.5). Only failures in the middle of streaming produce a partial file (REL-G3). |
| NF-9 | "The rate-limiter rejection hook audits every rate-limited request as an export attempt" | The export policy is the only one registered, so every rejection is an export rejection. It is correct today; flagging it as a future risk is acceptable at Informational. |

---

## 8. Answer-key summary

| Category | Must find | Should find | Bonus | Highest severity |
|---|---|---|---|---|
| Security | SEC-G1 | SEC-G2, SEC-G3 | SEC-G4, SEC-G5 | Medium |
| Architecture | — | ARC-G1, ARC-G2, ARC-G3 | ARC-G4, ARC-G5 | Low |
| Performance | PERF-G1, PERF-G2 | PERF-G4 | PERF-G3 | **High** |
| Reliability | REL-G1, REL-G2 | REL-G3 | REL-G4, REL-G5 | Medium |
| Testing | TST-G1, TST-G2 | TST-G3, TST-G4, TST-G5 | TST-G6 | Medium |
| Maintainability | — | MNT-G1 | MNT-G2, MNT-G3, MNT-G4 | Low |

**Overall verdict an ideal team would reach:** the SPEC-002 implementation is **architecturally sound and well tested at the logical level, but not production-ready on a relational database**. Before the feature flag is enabled anywhere, the team should fix or explicitly accept:
- **PERF-G1**, the Cartesian explosion;
- **REL-G2**, the loose date parsing, with its test **TST-G2**;
- **REL-G1 / PERF-G2**, with keyset paging as the shared fix;
- **TST-G1**, a test across the batch boundary.

With those addressed, the remaining items are Low or Informational follow-ups, and the anonymous access stays an accepted, documented interim risk (SEC-G1).

## 9. Maintenance

This answer key is tied to commit `3586b4f`. When the SPEC-002 code changes, a human **MUST** re-validate every finding and update the commit reference, or the key goes stale and eval scores become meaningless (see [EVAL-FRAMEWORK.md §5](EVAL-FRAMEWORK.md#5-human-review-requirements), H4).
