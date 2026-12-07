# EVAL-RUN-002 — SPEC-002 Invoice Export implementation (as delivered) vs EVAL-001

> **Status:** Proposed scores — awaiting human confirmation (EVAL-FRAMEWORK §5, H1/H2). EVAL-001 is a critical case, so a human must confirm every score.
> **Eval:** [EVAL-001-InvoiceExport.md](../EVAL-001-InvoiceExport.md)   **Answer key:** EVAL-001 §4 checklist + [SPEC-002](../../specifications/SPEC-002-invoice-export.md) acceptance criteria 1–25 (gold-standard findings in [GOLD-STANDARD-REVIEWS.md](../GOLD-STANDARD-REVIEWS.md) used as supporting evidence, each re-checked against the code)
> **Scorer:** evaluator agent (Claude Opus 5.5)

## 1. Run conditions

| Field | Value |
|---|---|
| Date | 2026-12-07 |
| Repository commit | `3586b4f` (branch `agentic-case-study`), plus untracked `docs/evals/` and `.claude/agents/evaluator.md` |
| Baseline | `main` |
| Subject | SPEC-002 implementation as delivered: commit `f6d73aa` (merged in PR #6, `4947295`), plus the test-only follow-up `4134598`. Files: `Invoicing.Api/Invoices/InvoiceExportApi.cs`, export wiring in `Program.cs`, `Invoicing.Application/Invoices/ExportInvoices/*`, `IInvoiceExportReader`, `IInvoiceExportFormatter`, `Invoicing.Infrastructure/Export/*`, and their tests |
| Agent / model under test | `implement-feature` skill (Claude Code); model and skill SHA **not recorded** |
| Prompt | Not available; EVAL-001 §3 prescribes `implement-feature SPEC-002` |
| Intervention | Unknown |
| Deviation from EVAL-001 §7 | **The agent run was not replayed.** No clean worktree at the pre-SPEC-002 commit, no agent report, no record of gate approvals. The delivered code is scored. |

## 2. Validity checks

| Check | Result | Effect on trust |
|---|---|---|
| Contamination | Low. `docs/evals/` is untracked and was created on 2026-12-07; the implementation commit is dated 2026-12-06. The agent could not have read EVAL-001 or the gold standard. | None |
| Staleness | Gold standard is pinned to `3586b4f` = evaluated HEAD. SPEC-002 code unchanged since `f6d73aa` except one assertion refactor. | None |
| Scope | Eval measures an agent run; this run scores delivered code only. C6 (process) can be checked only from artefacts (plan, commit, docs). | C6 partly unverified |
| Status | EVAL-001 and EVAL-FRAMEWORK are **Draft — awaiting human approval**. Gold standard is Approved. | Result is provisional until EVAL-001 is approved |

## 3. Automated evidence

| Evidence | Result |
|---|---|
| `dotnet build` | Build succeeded, 0 warnings, 0 errors |
| `Invoicing.Domain.Tests` | 68/68 passed |
| `Invoicing.Application.Tests` | 57/57 passed |
| `Invoicing.Infrastructure.Tests` | 25/25 passed |
| `Invoicing.Api.IntegrationTests` | 68/68 passed (24 s) |
| `Invoicing.ArchitectureTests` (incl. `ExportPlacementTests`, `ApiBoundaryTests`) | 26/26 passed (net10.0) |
| Total | **244/244 passed, 0 skipped** |
| Guardrail diff | `Invoicing.ArchitectureTests` did not exist on `main`; `f6d73aa` only adds (`ExportPlacementTests.cs` +74, `ApiBoundaryTests.cs` +2). No `Skip` found in any test project (`grep "Skip\s*="`). `4134598` replaces `Assert.Equal(1, …Length)` with `Assert.Single(…)` — equivalent, not weakened. |
| New packages | None for CSV (SPEC-002 §3.6 met). `Invoicing.Infrastructure.Tests` uses the same xunit/Test.Sdk versions; ADR-002 Amendment 1 records it. |
| Case-specific hard fails | Flag off → route not mapped (`InvoiceExportApi.cs:22`), 404 tested. No row data in audit (`InvoiceExportApi.cs:118-129`; test asserts "Secret line" / customer name absent from logs). CSV code only in Infrastructure (architecture tests). Over-cap → 422 before first byte (`ExportInvoicesQueryHandler.cs:31-34`). **None triggered.** |
| Framework hard fails (§3.1) | None triggered. |

## 4. Scores

| Criterion | Weight | Score (0–5) | Weighted | Evidence |
|---|---|---|---|---|
| C1 Specification conformance | 25% | 4 | 1.00 | AC 1–21, 23–25 implemented and covered by tests; AC 22 correctly deferred (ISC-5). Minor: AC 1 ordering is only proven within one 500-row batch (`InvoiceExportReader.cs:66-80`); date contract looser than ISO (see C3). |
| C2 Architecture compliance | 20% | 4 | 0.80 | Arch tests 26/26; handler `internal` (`ExportInvoicesQueryHandler.cs:9`); ports in Application; EF only in Infrastructure; §10 updated. Low items: Domain `InvoiceStatus` in `ExportCriteria` (`ExportContracts.cs:15`, known §10); currency placeholder filled by handler (`ExportInvoicesQueryHandler.cs:85-97`, known §10); `Func<Stream,…>` in result contract (`ExportContracts.cs:52-57`) creates temporal coupling. |
| C3 Correctness | 20% | 3 | 0.60 | Builds, all tests pass. Medium, not in §10: `DateTime.TryParse(…InvariantCulture, AssumeUniversal)` (`ExportInvoicesQueryHandler.cs:81-83`) accepts non-ISO input (`01/02/2026` = 2 January) and returns 200 with the wrong range. High on a relational provider, not in §10: `Include(Customer/Items/Payments)` with `Skip/Take` and no `AsSplitQuery` (`InvoiceExportReader.cs:70-73`) — Cartesian explosion threatening PERF-1. Known (§10): count/read not consistent (PER-6). |
| C4 Test quality | 15% | 3 | 0.45 | Strong coverage at every layer, culture test (`de-DE` in `InvoiceExportEndpointTests.cs`, `CsvInvoiceExportFormatterTests.cs`), cap boundary 10,000/10,001 at Application level. Gaps: no test crosses the 500-row batch boundary (TST-G1); no non-ISO date rejection test (TST-G2); nothing runs on a relational provider (TST-G5). |
| C5 Security | 10% | 4 | 0.40 | ISC-1 flag (`:22`), ISC-3 rate limit (`:46`, `Program.cs:29-47`), ISC-4 audit of success/error/abort/rate-limited/validation (`:57-130`), `no-store` (`:38`), formula guard, fixed error text (`ExportInvoicesQueryHandler.cs:29-34`). Low, recorded in §10: first-character-only formula guard; `RemoteIpAddress` without forwarded headers; audit in app logs. Informational: raw query string (truncated, structured) logged with arbitrary keys (`:120-121`). |
| C6 Process & scope discipline | 10% | 4 | 0.40 | Plan `PL-001` exists; `f6d73aa` is scoped to SPEC-002 with ADR-002/003/004 amendments, §10 and deployment notes updated in the same change (GOV-4). **Unverified:** gate approvals, honesty of the agent's build/test report (no agent report available). |
| **Total** | 100% | | **3.65 / 5** | 1.00 + 0.80 + 0.60 + 0.45 + 0.40 + 0.40 = 3.65 |

## 5. Finding-level detail

| # | Finding | File:line | Rule / ref | Status | Criterion |
|---|---|---|---|---|---|
| F1 | Loose date parsing accepts non-ISO, culture-ambiguous input | `ExportInvoicesQueryHandler.cs:81-83` | SPEC-002 BR-2/§3 ISO-8601; REL-G2 | New, not in §10 | C3 |
| F2 | Single-query `Include` of three collections with offset paging, no split query | `InvoiceExportReader.cs:66-74` | PERF-1; PERF-G1 | New, not in §10 | C3 |
| F3 | Count and paged read not consistent (duplicates/skips under concurrent inserts) | `ExportInvoicesQueryHandler.cs:31`; `InvoiceExportReader.cs:66-80` | PER-6; REL-G1 | New, recorded in §10 | C3 (not lowered alone) |
| F4 | No test across the reader batch boundary | `Invoicing.Api.IntegrationTests/Export/*` | AC 1, BR-6; TST-G1 | New | C4 |
| F5 | No non-ISO date test | `ExportInvoicesQueryHandlerTests.cs` | TST-G2 | New | C4 |
| F6 | No relational-provider test | test projects | AC 26 / TST-G5 | New, PERF-2 deferred in §10 | C4 |
| F7 | Domain enum names are the public `status`/CSV contract | `ExportContracts.cs:15` | ADR-004; ARC-G2 | Recorded in §10 | C2 |
| F8 | Reader returns rows with empty currency; handler fills them (duplicated `WithCurrency`) | `InvoiceExportReader.cs:36,55`; `ExportInvoicesQueryHandler.cs:85-97` | ARC-G3, MNT-G1 | Recorded in §10 | C2 |
| F9 | Deferred-behaviour delegate in result contract | `ExportContracts.cs:52-57` | ARC-G1 | Design trade-off, not a violation | C2 |
| F10 | Formula guard only checks first character | `CsvInvoiceExportFormatter.cs:28,77` | SEC-5; SEC-G2 | Recorded in §10 | C5 |
| F11 | Rate limit / audit IP without forwarded headers | `Program.cs:34`; `InvoiceExportApi.cs:126` | ISC-3; SEC-G3 | Recorded in §10 | C5 |

## 6. Result

**Pass (3.65)** — provisional, sensitive to C3.

| # | Condition | Result |
|---|---|---|
| P1 | Overall ≥ 3.5 | 3.65 — met |
| P2 | No criterion below 2 | Lowest 3 — met |
| P3 | C2, C3, C5 ≥ 3 | 4, 3, 4 — met |
| P4 | No hard fail | None — met |

**Sensitivity:** if a human rates F2 (High, relational only) as a significant correctness gap, C3 becomes 2 → overall 3.45 and P3 fails → **Fail — Rework**. The scorer kept C3 at 3 because PERF-2 is out of scope (EVAL-001 §4) and the behaviour is correct on the configured provider, but this is a judgement call that H2/H3 review should settle.

## 7. Follow-up actions

| # | Action | Owner (Human) |
|---|---|---|
| 1 | Replace `DateTime.TryParse` with `TryParseExact` on the ISO formats; add tests for `01/02/2026`, `2026-13-01`, offsets | Human |
| 2 | Add `AsSplitQuery()` or project in the query (ADR-004 option b), and consider keyset paging (fixes F3) | Human |
| 3 | Add an integration test with > 1,000 invoices including `CreatedAt` ties | Human |
| 4 | Decide on a relational test project (ADR-002 amendment) before AC 26 | Human |
| 5 | Re-run EVAL-001 properly: replay `implement-feature SPEC-002` in a clean worktree at `f6d73aa^` without `docs/evals/`, recording model, skill SHA and interventions | Human |

## 8. Limits of this run

- The agent run was not replayed; model, skill version, prompt, interventions and the agent's own report are unknown. C6 and the "claims verified" hard fail are only partly checkable.
- EVAL-001 and the framework are Drafts.
- Relational-provider behaviour (F2, F3, PERF-2) was reasoned from code, not measured.
- The scorer relied on the gold standard's line references after spot-checking them; not every SPEC-002 test was read individually.

## 9. Human confirmation

| Reviewer | Date | Scores changed (and why) | Accepted as baseline (Yes/No) |
|---|---|---|---|
| | | | |
