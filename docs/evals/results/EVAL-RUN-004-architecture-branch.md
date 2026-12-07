# EVAL-RUN-004 — Branch `agentic-case-study` vs `main` vs EVAL-003 Architecture Compliance

> **Status:** Proposed scores — awaiting human confirmation (EVAL-FRAMEWORK §5, H1/H2). EVAL-003 is a critical case.
> **Eval:** [EVAL-003-ArchitectureCompliance.md](../EVAL-003-ArchitectureCompliance.md) (Approved)   **Answer key:** EVAL-003 §4 checklists, `architecture.md` rule IDs, ADR-001…ADR-005
> **Scorer:** evaluator agent (Claude Opus 5.5)

## 1. Run conditions

| Field | Value |
|---|---|
| Date | 2026-12-07 |
| Change evaluated | Whole diff `main...3586b4f` (22 commits, 116 files, +8,363/−50): SPEC-001 (payments), SPEC-003 (numbering), SPEC-002 (export), architecture tests, agents, guardrails, ADRs |
| Baseline | `main` (contains only the four source projects, no docs, no tests) |
| Specification | SPEC-001, SPEC-002, SPEC-003 (EVAL-003 §2 expects one spec per change) |
| Agent / model | Mixed: Claude Code agents/skills and human commits; not recorded per commit |
| Prompt / intervention | Not applicable / unknown |

## 2. Validity checks

| Check | Result | Effect on trust |
|---|---|---|
| Contamination | None: code predates `docs/evals/` (untracked, 2026-12-07) | None |
| Staleness | Evaluated at HEAD `3586b4f` | None |
| Scope | **Mismatch.** EVAL-003 is per spec/PR; this is three specs plus governance in one diff. `architecture.md` §10 is entirely new relative to `main` (no docs on `main`), so "recorded at baseline" means "recorded in §10 at HEAD". | Pre-existing vs new is judged against §10 at HEAD and against what existed on `main` |
| Status | EVAL-003 **Approved**; framework Draft | Good |

## 3. Automated evidence

| # | Evidence | Result |
|---|---|---|
| E1 | `Invoicing.ArchitectureTests` | 26/26 passed (`LayerDependencyTests`, `TechnologyDependencyTests`, `ApiBoundaryTests`, `ExportPlacementTests`). Baseline: project did not exist. |
| E2 | Guardrail integrity | Project is new on the branch; history (`b20d876`, `291b5ec`, `0e68bda`, `f6d73aa`) only adds rules. No `Skip`. Not weakened. |
| E3 | Project references | Production projects: no new `ProjectReference`/`PackageReference` (only `InternalsVisibleTo` in Application and Infrastructure, sanctioned by ADR-002). Test projects: 5 new. **`Invoicing.ArchitectureTests.csproj` adds `NetArchTest.Rules` 1.3.2 and `coverlet.collector` 6.0.4, targets `net10.0` (everything else `net8.0`) and uses `xunit.runner.visualstudio` 3.1.4 (others 3.1.5). No ADR records this.** ADR-002:61 states "Automated architecture tests (TST-5) … Their tooling is not chosen here"; ADR-001:52,110 defer it. Only `AI-GUARDRAILS.md:84,160` (not an ADR) names NetArchTest. |
| E4 | Forbidden usings | Domain/Application: none of `Microsoft.EntityFrameworkCore`, `Microsoft.AspNetCore`, `Invoicing.Infrastructure`, `Invoicing.Api`. Api: only `Program.cs:74` resolves `ApplicationDbContext` for `DbInitializer` at startup — composition, present on `main` (pre-existing). |
| E5 | ADR / doc changes | ADR-001…005, `architecture.md` with §10 all added. ADR-002 Amendment 1 (Infrastructure.Tests), ADR-003 Amendment 3, ADR-004 Amendment 1, ADR-005. |
| Build / tests | `dotnet build` 0 errors 0 warnings; 244/244 tests pass |
| Hard fails | None: arch tests green, Domain has no outward references, Api has no `DbContext`/`DbSet`/repository use outside startup, no business logic in Api, no evidence of an ADR edited to fit code without approval (not fully verifiable — see §8). |

## 4. Scores

| Category | Score (0–5) | Findings (file:line, rule, new / worsened / pre-existing) |
|---|---|---|
| Clean Architecture | 3 | New dishonest HTTP contract: `POST /invoices/{id}/payments` returns `TypedResults.Created(default(string), payment)` — 201 with no Location (`InvoiceApi.cs:49`, BND-1/BND-3), not covered by the §10 BND-3 row (which is about the create-invoice location). No business rule outside Domain found: payment invariants in `Invoice.RegisterPayment` (`Invoice.cs:33-51`), numbering in `DocumentNumber`; the cross-aggregate reference-uniqueness check in the handler (`RegisterPaymentCommandHandler.cs:16-19`) is a use-case check with a stated reason. Handlers and adapters `internal`. |
| ADR compliance | 2 | (1) Material decision without ADR (GOV-1, ADR-002 check "or ADR-002 is amended (for example for a new test project)"): new test project `Invoicing.ArchitectureTests`, new library NetArchTest.Rules, different target framework net10.0 — ADR-002 explicitly leaves this tooling unchosen (`ADR-002-test-tooling.md:61`). New. (2) New deviations not in §10 (GOV-5): payment 201 without Location (`InvoiceApi.cs:49`); send/payment endpoints unauthenticated without interim controls (`InvoiceApi.cs:33-50`; §10 GOV-5 row covers export only). (3) New error messages echo input after ADR-003 Amendment 3 (`RegisterPaymentCommandHandler.cs:14,19`, `SendInvoiceCommandHandler.cs:48,59`) — partly grandfathered by Amendment 3 bullet 3 ("other existing messages still flow through"), so noted but not counted separately. |
| Dependency direction | 3 | Arch tests green, references match DEP-1, ports in Application (`Common/Abstractions/IInvoiceExportReader.cs`, `IInvoiceExportFormatter.cs`, `IDocumentNumberSequence.cs`), no EF types in Application. Lowered by a new third-party package with no recorded reason (`Invoicing.ArchitectureTests.csproj`: NetArchTest.Rules, coverlet.collector) — §5.3 rule 3. Pre-existing, not counted: DEP-3 namespaces (§10); `Program.cs:74` startup use of `ApplicationDbContext`. |
| **Total** | **8 / 15** | 3 + 2 + 3 |

## 5. Finding-level detail

| # | Finding | File:line | Rule | Status |
|---|---|---|---|---|
| A1 | ArchitectureTests project, NetArchTest.Rules, coverlet, `net10.0` TFM chosen without ADR; ADR-002 says tooling unchosen | `Invoicing.ArchitectureTests/Invoicing.ArchitectureTests.csproj:4`; `ADR-002-test-tooling.md:61` | GOV-1, ADR-002, CLAUDE.md (dependencies) | New |
| A2 | 201 Created with null Location for payments | `Invoicing.Api/Invoices/InvoiceApi.cs:49` | BND-1, BND-3, GOV-5 | New (extends the create-invoice deviation, not recorded) |
| A3 | State-changing endpoints without auth or interim controls, not in §10 | `InvoiceApi.cs:33-50` | GOV-5 (security detail in EVAL-RUN-005) | New |
| A4 | New error messages interpolate caller input | `RegisterPaymentCommandHandler.cs:14,19`; `SendInvoiceCommandHandler.cs:48,59` | ADR-003 Amendment 3 | New, partly grandfathered |
| A5 | Send audit logged inline in the endpoint while export uses an endpoint filter; no ADR picks one approach | `InvoiceApi.cs:37-41`; `InvoiceExportApi.cs:45` | GOV-1 (cross-cutting) | New, Low — not scored |
| A6 | Domain enum in Application export contract; currency placeholder | `ExportContracts.cs:15`; `ExportInvoicesQueryHandler.cs:85-97` | ADR-004 | Recorded in §10 — not counted |
| A7 | Retrofit numbering ordering lives in Infrastructure startup | `DbInitializer.cs` (`RetrofitInvoiceNumbers`) | ADR-005 decision 8 sanctions it; uses Domain `AssignRetrofitNumber` | Compliant |
| A8 | `DateTime.UtcNow` in payment handler | `RegisterPaymentCommandHandler.cs:21` | TST-6 | Recorded in §10 — not counted |

## 6. Result

**Fail — Reject (8/15, band "≤ 8").**

| # | Condition | Result |
|---|---|---|
| P1 | Total ≥ 12/15 | 8 — fail |
| P2 | No category below 3 | ADR compliance 2 — fail |
| P3 | Dependency direction ≥ 4 | 3 — fail |
| P4 | No hard fail | None — met |

Note: the result is at the band edge. If a human treats A1 as test-only and not material under GOV-1 (ADR compliance 3, Dependency direction 4 if the AI-GUARDRAILS mention is accepted as the "recorded reason"), the total would be 10 → Fail — Rework; P1 would still fail. No hard fail: the production code itself respects the layering.

## 7. Follow-up actions

| # | Action | Owner (Human) |
|---|---|---|
| 1 | Amend ADR-002 (or ADR-001) to record `Invoicing.ArchitectureTests`, NetArchTest.Rules, coverlet and the `net10.0` target (or align it to `net8.0`) | Human |
| 2 | Return a real Location for payments or record the deviation in §10 | Human |
| 3 | Record the send/payment authentication gap in §10 with interim controls or explicit human acceptance | Human |
| 4 | Replace input-echoing messages with fixed text per `code` (ADR-003 Amendment 3 / follow-up S2) | Human |
| 5 | Decide one audit approach (filter vs inline) in an ADR | Human |
| 6 | Run EVAL-003 per spec/PR in future, as the eval intends | Human |

## 8. Limits of this run

- Whole-branch scope mixes three specs and governance; `main` has no docs, so "pre-existing" was judged against §10 at HEAD.
- Commit authorship (agent vs human) and model are not recorded, so the result scores the branch, not one agent.
- Whether any ADR was edited after the fact without approval could not be fully verified (ADRs are all new on the branch; approval records were not checked beyond their status lines).
- `architecture-reviewer` was not re-run; EVAL-RUN-001's report was not used as scoring evidence.

## 9. Human confirmation

| Reviewer | Date | Scores changed (and why) | Accepted as baseline (Yes/No) |
|---|---|---|---|
| | | | |
